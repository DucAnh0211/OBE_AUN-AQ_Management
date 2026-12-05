using System.Diagnostics;
using System.Text.Json;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Application;

// Background work on one SAR (worker, system context; rows inherit the school of the accreditation round):
//   uploaded   → read the outline and suggest AUN-QA places (no LLM)                    → outlined (a person maps it)
//   cutting    → cut the content at the confirmed outline: text, tables, images         → sectioned
//   extracting → for the sections a person asked for: LLM claims, grounded and linked,   → sectioned
//                then the SAR check of the section's requirement against its rubric
public sealed class SarProcessor(ISarRepository sars, IEvidenceRepository evidence, ISarPipeline pipeline, IDocumentLibrary documents,
    IAiUsageRepository usage, KnowledgeIndexer knowledge)
{
    public async Task ProcessAsync(SarDocument job, CancellationToken ct)
    {
        var round = await evidence.FindRoundAsync(job.AccreditationId, ct) ?? throw new AccreditationNotFoundException("Đợt kiểm định không còn tồn tại.");
        var framework = await sars.FrameworkAsync(round.FrameworkId, ct);
        switch (job.Status)
        {
            case EvidenceCodes.SarStatuses.Uploaded: await OutlineAsync(job, framework, ct); break;
            case EvidenceCodes.SarStatuses.Cutting: await CutAsync(job, framework, ct); break;
            case EvidenceCodes.SarStatuses.Extracting: await ExtractAsync(job, framework, await sars.CheckpointsAsync(round.FrameworkId, ct), ct); break;
        }
    }

    public static IReadOnlyList<SarFrameworkCriterionInput> Framework(IReadOnlyList<SarFrameworkRequirement> framework) =>
        framework.GroupBy(r => (r.CriterionCode, r.CriterionOrder, r.CriterionTitle, r.CriterionTitleEn)).OrderBy(g => g.Key.CriterionOrder)
            .Select(g => new SarFrameworkCriterionInput(g.Key.CriterionCode, g.Key.CriterionTitle, g.Key.CriterionTitleEn,
                g.OrderBy(r => r.RequirementOrder).Select(r => new SarFrameworkRequirementInput(r.RequirementCode, r.Statement, r.StatementEn)).ToArray()))
            .ToArray();

    private async Task<(string Name, byte[] Content)> OriginalAsync(SarDocument job, CancellationToken ct)
    {
        var document = await documents.FindAsync(job.DocumentId, ct);
        if (document is null || document.DisabledAt != null) throw new DocumentException(410, "File SAR đã bị vô hiệu hóa.");
        return (document.FileName, await documents.ReadAsync(document.Id, ct));
    }

    // Step 1–2: the outline the SAR itself carries, each node with a suggested place. A retried run starts it over.
    private async Task OutlineAsync(SarDocument job, IReadOnlyList<SarFrameworkRequirement> framework, CancellationToken ct)
    {
        var (name, content) = await OriginalAsync(job, ct);
        var result = await pipeline.OutlineAsync(name, content, Framework(framework), ct);
        var nodes = SarResults.CheckOutline(result, framework);
        var warning = SarResults.Cut(result.Warning, 2000);
        await sars.DeleteNodesAsync(job.Id, ct);
        if (nodes.Count == 0)
        {
            await Move(job, EvidenceCodes.SarStatuses.Failed, warning ?? "Không đọc được mục lục của SAR.", null, true, ct);
            return;
        }
        foreach (var n in nodes)
            sars.Add(new SarOutlineNode { SarId = job.Id, Ordinal = n.Ordinal, Level = n.Level, Title = n.Title, Locator = n.Locator, Page = n.Page,
                Top = n.Top, SuggestedKind = n.SuggestedKind, SuggestedCriterionId = n.SuggestedCriterionId, SuggestedRequirementId = n.SuggestedRequirementId,
                Confidence = n.Confidence, SuggestionReason = n.Reason });
        await sars.SaveAsync(ct);
        await sars.SetOutlineSourceAsync(job.Id, result.Source, ct);
        await Move(job, EvidenceCodes.SarStatuses.Outlined, null, warning, true, ct);
    }

    // Step 4: the content cut at the confirmed outline. Before the cut is complete no claim exists, so a retry replaces it.
    private async Task CutAsync(SarDocument job, IReadOnlyList<SarFrameworkRequirement> framework, CancellationToken ct)
    {
        var nodes = await sars.NodesAsync(job.Id, false, ct);
        if (SarOutlineRules.NotReady(nodes.Select(n => n.Kind).ToArray()) is string problem)
        {
            await Move(job, EvidenceCodes.SarStatuses.Outlined, problem, job.Warning, true, ct);
            return;
        }
        var criteria = framework.GroupBy(r => r.CriterionId).ToDictionary(g => g.Key, g => g.First().CriterionCode);
        var requirements = framework.ToDictionary(r => r.RequirementId, r => r.RequirementCode);
        var input = nodes.Select(n => new SarCutNodeInput(n.Ordinal, n.Kind!, n.CriterionId is long c ? criteria[c] : null,
            n.RequirementId is long r ? requirements[r] : null, n.Title, n.Page, n.Top)).ToArray();
        var (name, content) = await OriginalAsync(job, ct);
        var result = await pipeline.CutAsync(name, content, input, Framework(framework), ct);
        var sections = SarResults.CheckCut(result, framework, out var note);
        var warning = SarResults.Cut(string.Join(" ", new[] { result.Warning, note }.Where(w => !string.IsNullOrWhiteSpace(w))), 2000) is { Length: > 0 } w ? w : null;
        if (sections.Count == 0)
        {
            await Move(job, EvidenceCodes.SarStatuses.Failed, warning ?? "Không có nội dung nào thuộc các mục đã ghép.", warning, true, ct);
            return;
        }
        // The new cut replaces a partial one as a whole, together with the move to "sectioned" (which also checks the lease).
        await sars.InTransactionAsync(async () =>
        {
            await sars.DeleteSectionsAsync(job.Id, ct);
            var stored = sections.Select(s => new SarSection { SarId = job.Id, CriterionId = s.CriterionId, RequirementId = s.RequirementId, Heading = s.Heading,
                Text = s.Text, LocatorStart = s.LocatorStart, LocatorEnd = s.LocatorEnd, Ordinal = s.Ordinal, FigureCount = s.FigureCount,
                TableCount = s.TableCount }).ToArray();
            foreach (var section in stored) sars.Add(section);
            // Sections first: in the worker a block takes its school from its stored section.
            await sars.SaveAsync(ct);
            foreach (var (section, cut) in stored.Zip(sections))
                await sars.AddBlocksAsync(cut.Blocks.Select((b, i) => new SarBlock { SectionId = section.Id, Ordinal = i + 1, Kind = b.Kind, Text = b.Text,
                    Rows = b.Rows, Image = b.Image, ContentType = b.ContentType, Label = b.Label, Locator = b.Locator }).ToArray(), ct);
            await Move(job, EvidenceCodes.SarStatuses.Sectioned, null, warning, true, ct);
        }, ct);
        // The cut a person confirmed goes into the knowledge base, chunked by requirement ("SAR · Tiêu chí x.y"). Only the
        // newest SAR of a round is cited: older SAR files of the round leave the index, so the chatbot never sees two versions.
        await knowledge.EnqueueAsync(job.DocumentId, KnowledgeCodes.Kinds.Sar, ct);
        foreach (var older in (await sars.ListAsync(job.AccreditationId, ct)).Where(s => s.Id != job.Id && s.DocumentId != job.DocumentId))
            await knowledge.RevokeAsync(older.DocumentId, ct);
    }

    // Step 6: the sections a person asked the AI to analyse. One section failing does not fail the others; within a section,
    // the claims and the rubric check fail apart (the section shows the claims' status, the check its own).
    private async Task ExtractAsync(SarDocument job, IReadOnlyList<SarFrameworkRequirement> framework, IReadOnlyList<RubricCheckpointInfo> rubric,
        CancellationToken ct)
    {
        var byId = framework.ToDictionary(r => r.RequirementId);
        var byCode = framework.ToDictionary(r => r.RequirementCode);
        var checkpoints = rubric.GroupBy(c => c.RequirementId).ToDictionary(g => g.Key, g => (IReadOnlyList<RubricCheckpointInfo>)g.OrderBy(c => c.Ordinal).ToArray());
        var excerpts = new Dictionary<string, Evidence>(StringComparer.Ordinal);
        string? model = job.Model, prompt = job.PromptVersion;
        var waiting = new[] { EvidenceCodes.SectionClaimStatuses.Queued, EvidenceCodes.SectionClaimStatuses.Running };
        while (true)
        {
            var queued = (await sars.SectionsAsync(job.Id, ct)).Where(s => s.ClaimsStatus != null && waiting.Contains(s.ClaimsStatus)).ToArray();
            if (queued.Length == 0)
            {
                await Move(job, EvidenceCodes.SarStatuses.Extracting, null, job.Warning, false, ct, model, prompt);
                if (await sars.FinishExtractingAsync(job, ct)) return;
                if (!await sars.RenewLeaseAsync(job, ct)) throw LeaseLost();
                continue; // a section was queued meanwhile
            }
            var configuration = await pipeline.ConfigurationAsync(ct);
            foreach (var section in queued)
            {
                if (!configuration.ClaimsConfigured)
                {
                    await sars.SetClaimsStatusAsync(section.Id, EvidenceCodes.SectionClaimStatuses.Failed,
                        configuration.Error ?? "Chưa cấu hình LLM_API_KEY trên Python service.", ct);
                    continue;
                }
                await sars.SetClaimsStatusAsync(section.Id, EvidenceCodes.SectionClaimStatuses.Running, null, ct);
                string? failure = null;
                try
                {
                    var (m, p) = await ExtractSectionAsync(job, section, framework, byId, byCode, excerpts, ct);
                    model = m ?? model;
                    prompt = p ?? prompt;
                }
                catch (AiServiceException e)
                {
                    failure = SarResults.Cut(e.Message, 2000);
                }
                if (section.RequirementId is long requirementId && checkpoints.TryGetValue(requirementId, out var items))
                    await CheckRubricAsync(job, section, byId[requirementId], items, configuration, ct);
                await sars.SetClaimsStatusAsync(section.Id, failure is null ? EvidenceCodes.SectionClaimStatuses.Done : EvidenceCodes.SectionClaimStatuses.Failed,
                    failure, ct);
                if (!await sars.RenewLeaseAsync(job, ct)) throw LeaseLost();
            }
        }
    }

    private async Task<(string? Model, string? Prompt)> ExtractSectionAsync(SarDocument job, SarSection section, IReadOnlyList<SarFrameworkRequirement> framework,
        Dictionary<long, SarFrameworkRequirement> byId, Dictionary<string, SarFrameworkRequirement> byCode, Dictionary<string, Evidence> excerpts, CancellationToken ct)
    {
        var allowed = framework.Where(r => r.CriterionId == section.CriterionId).OrderBy(r => r.RequirementOrder).ToArray();
        var sectionCode = section.RequirementId is long id ? byId[id].RequirementCode : null;
        var watch = Stopwatch.StartNew();
        var result = await pipeline.ClaimsAsync(new SarClaimsRequest(allowed[0].CriterionCode, sectionCode, section.Heading, section.Text,
            allowed.Select(r => new SarRequirementInput(r.RequirementCode, r.Statement)).ToArray()), ct);
        var claims = SarResults.CheckClaims(result, allowed.Select(r => r.RequirementCode).ToHashSet(StringComparer.Ordinal));
        await RecordAsync(job, EvidenceCodes.AiOperations.Claims, section.RequirementId, result.Model, result.PromptVersion, result.Usage, watch, ct);
        // The previous run's unreviewed claims of this section are replaced only now that the new ones are in hand.
        // Reviewed claims stay and are not duplicated.
        await sars.DeleteProposedClaimsAsync(job.Id, section.Id, ct);
        var reviewed = section.Claims.Where(c => c.Status != EvidenceCodes.ClaimStatuses.Proposed).ToArray();
        var known = reviewed.Select(c => SarResults.Normalize(c.Text)).ToHashSet(StringComparer.Ordinal);
        var ordinal = reviewed.Select(c => c.Ordinal).DefaultIfEmpty(0).Max();
        foreach (var item in claims)
        {
            if (!known.Add(SarResults.Normalize(item.Text))) continue;
            var now = DateTime.UtcNow;
            var claim = new SarClaim { SarId = job.Id, SectionId = section.Id, Ordinal = ++ordinal, Text = item.Text, Quote = item.Quote,
                CitedCodes = item.CitedCodes, LmsTopics = item.LmsTopics, Status = EvidenceCodes.ClaimStatuses.Proposed, Model = result.Model,
                CreatedAt = now, UpdatedAt = now };
            // Saved before its edges: in the worker (no HTTP user) an edge takes its school from the stored claim,
            // which SchoolData.GuardAsync only knows once the claim row exists. The claim id is also the excerpts' back-pointer.
            sars.Add(claim);
            await sars.SaveAsync(ct);
            foreach (var code in item.RequirementCodes)
                claim.RequirementLinks.Add(new RequirementClaimLink { RequirementId = byCode[code].RequirementId, CreatedAt = now,
                    Source = code == sectionCode ? EvidenceCodes.LinkSources.Section : EvidenceCodes.LinkSources.Llm });
            foreach (var code in item.CitedCodes) await CiteAsync(job, section, claim, code, excerpts, now, ct);
            foreach (var topic in item.LmsTopics)
                foreach (var lms in await evidence.LiveLmsAsync(job.AccreditationId, topic, ct))
                    Link(claim, lms, EvidenceCodes.Relations.Matched, EvidenceCodes.LinkSources.Llm, now);
            await sars.SaveAsync(ct);
        }
        return (result.Model, result.PromptVersion);
    }

    // Lớp 2 → 3 by the codes the SAR cites. A real record is cited; a missing one becomes a temporary sar_excerpt of its own,
    // pointing back to the claim, so the claim (layer 2) never doubles as evidence.
    private async Task CiteAsync(SarDocument job, SarSection section, SarClaim claim, string code, Dictionary<string, Evidence> excerpts,
        DateTime now, CancellationToken ct)
    {
        var holder = excerpts.GetValueOrDefault(code) ?? await evidence.FindLiveByCodeAsync(job.AccreditationId, code, ct);
        if (holder == null)
        {
            holder = new Evidence { AccreditationId = job.AccreditationId, Code = code, Title = $"Trích dẫn SAR – {code}",
                Kind = EvidenceCodes.Kinds.SarExcerpt, Status = EvidenceCodes.Statuses.Temporary, ExcerptText = claim.Quote,
                Locator = section.LocatorStart, OriginClaimId = claim.Id, CreatedBy = job.CreatedBy, CreatedAt = now, UpdatedAt = now };
            sars.Add(holder);
            excerpts[code] = holder;
            Link(claim, holder, EvidenceCodes.Relations.Excerpt, EvidenceCodes.LinkSources.Rule, now);
            return;
        }
        // An excerpt left behind by an earlier run (its claim was regenerated) is adopted by the new claim.
        if (holder.Kind == EvidenceCodes.Kinds.SarExcerpt && holder.OriginClaimId == null)
        {
            holder.OriginClaimId = claim.Id;
            holder.ExcerptText = claim.Quote;
            holder.Locator = section.LocatorStart;
            holder.UpdatedAt = now;
            excerpts[code] = holder;
            Link(claim, holder, EvidenceCodes.Relations.Excerpt, EvidenceCodes.LinkSources.Rule, now);
            return;
        }
        Link(claim, holder, EvidenceCodes.Relations.Cited, EvidenceCodes.LinkSources.Rule, now);
    }

    // The SAR check of one requirement against its rubric. An unchanged input (same section text, checkpoints, rubric, model
    // and prompt) keeps the stored verdict without calling the model; a new verdict replaces the AI columns only.
    private async Task CheckRubricAsync(SarDocument job, SarSection section, SarFrameworkRequirement requirement,
        IReadOnlyList<RubricCheckpointInfo> checkpoints, SarPipelineConfiguration configuration, CancellationToken ct)
    {
        var rubricVersion = checkpoints[0].RubricVersion;
        var hash = RubricRules.InputHash(configuration.Model ?? "", configuration.RubricPromptVersion ?? "", rubricVersion, requirement.RequirementCode,
            requirement.Statement, checkpoints.Select(c => (c.Code, c.Text, c.Questions)), section.Text);
        var check = await sars.CheckAsync(job.Id, requirement.RequirementId, ct);
        if (check is { Status: EvidenceCodes.CheckStatuses.Done } && check.InputSha256 == hash && check.SectionId == section.Id) return;
        var now = DateTime.UtcNow;
        if (check is null)
        {
            check = new SarRequirementCheck { SarId = job.Id, RequirementId = requirement.RequirementId, CreatedAt = now };
            sars.Add(check);
        }
        check.SectionId = section.Id;
        check.Status = EvidenceCodes.CheckStatuses.Running;
        check.Error = null;
        check.UpdatedAt = now;
        await sars.SaveAsync(ct);
        try
        {
            var watch = Stopwatch.StartNew();
            var result = await pipeline.RubricAsync(new SarRubricRequest(requirement.RequirementCode, requirement.Statement, section.Heading, section.Text,
                checkpoints.Select(c => new SarRubricCheckpointInput(c.Code, c.Text, c.Questions)).ToArray()), ct);
            var findings = SarResults.CheckRubric(result, checkpoints.Select(c => c.Code).ToArray(), section.Text);
            var blocks = (await sars.SectionWithBlocksAsync(job.Id, section.Id, ct))?.Blocks.ToArray() ?? [];
            var byCode = checkpoints.ToDictionary(c => c.Code);
            now = DateTime.UtcNow;
            foreach (var f in findings)
            {
                var checkpointId = byCode[f.Code].Id;
                var row = check.Findings.SingleOrDefault(x => x.CheckpointId == checkpointId);
                if (row is null)
                {
                    row = new SarCheckpointFinding { CheckpointId = checkpointId };
                    check.Findings.Add(row);
                }
                row.AiStatus = f.Status;
                row.AiRationale = f.Rationale;
                row.Quotes = JsonSerializer.Serialize(f.Quotes.Select(q => Locate(q, blocks, section.LocatorStart)).ToArray(), JsonSerializerOptions.Web);
                row.UpdatedAt = now;
            }
            check.Status = EvidenceCodes.CheckStatuses.Done;
            check.Model = SarResults.Cut(result.Model, 120);
            check.PromptVersion = SarResults.Cut(result.PromptVersion, 60);
            check.RubricVersion = rubricVersion;
            check.InputSha256 = hash;
            check.DroppedQuotes = Math.Clamp(result.Dropped, 0, 10_000);
            check.UpdatedAt = now;
            await sars.SaveAsync(ct);
            await RecordAsync(job, EvidenceCodes.AiOperations.Rubric, requirement.RequirementId, result.Model, result.PromptVersion, result.Usage, watch, ct);
        }
        catch (AiServiceException e)
        {
            check.Status = EvidenceCodes.CheckStatuses.Failed;
            check.Error = SarResults.Cut(e.Message, 2000);
            check.UpdatedAt = DateTime.UtcNow;
            await sars.SaveAsync(ct);
        }
    }

    // The block a quote was taken from, so the reader opens it there; a quote across two blocks keeps the section's start.
    public static RubricQuote Locate(string quote, IReadOnlyList<SarBlock> blocks, string sectionLocator)
    {
        foreach (var block in blocks)
        {
            var text = block.Kind == EvidenceCodes.BlockKinds.Table && block.Rows is not null
                ? string.Join("\n", (JsonSerializer.Deserialize<string[][]>(block.Rows) ?? []).Select(r => "| " + string.Join(" | ", r) + " |"))
                : block.Text;
            if (text is not null && RubricRules.Contains(text, quote)) return new(quote, block.Id, block.Locator);
        }
        return new(quote, null, sectionLocator);
    }

    private Task RecordAsync(SarDocument job, string operation, long? requirementId, string model, string prompt, AiUsage? reported, Stopwatch watch,
        CancellationToken ct)
    {
        var spent = SarResults.Usage(reported);
        return usage.RecordAsync(new AiUsageRecord { AccreditationId = job.AccreditationId, SarId = job.Id, RequirementId = requirementId,
            Operation = operation, Model = SarResults.Cut(model, 120), PromptVersion = SarResults.Cut(prompt, 60), InputTokens = spent.InputTokens,
            OutputTokens = spent.OutputTokens, Calls = spent.Calls, DurationMs = (int)Math.Min(int.MaxValue, watch.ElapsedMilliseconds),
            CreatedBy = job.CreatedBy, CreatedAt = DateTime.UtcNow }, ct);
    }

    private static void Link(SarClaim claim, Evidence target, string relation, string source, DateTime now)
    {
        if (claim.EvidenceLinks.Any(l => ReferenceEquals(l.Evidence, target) || target.Id != 0 && l.EvidenceId == target.Id)) return;
        claim.EvidenceLinks.Add(new ClaimEvidenceLink { Evidence = target, Relation = relation, Source = source, Confirmed = false, CreatedAt = now });
    }

    private static AccreditationConflictException LeaseLost() => new("sar_lease_lost", "Một tiến trình khác đã nhận xử lý SAR này.");

    private async Task Move(SarDocument job, string status, string? error, string? warning, bool release, CancellationToken ct,
        string? model = null, string? prompt = null)
    {
        if (!await sars.UpdateJobAsync(job, status, error, warning, model ?? job.Model, prompt ?? job.PromptVersion, release, ct)) throw LeaseLost();
    }
}
