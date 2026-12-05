using System.Text.Json;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Application;

// AI SAR check, user side. Same permissions as the evidence store: school admins write, lecturers read, students none.
// Flow: upload → outline read (worker) → a person maps the outline to AUN-QA → confirm → cut (worker) → read →
// AI claims per requirement on request (worker) → review.
public sealed class SarService(EvidenceService evidence, ISarRepository sars, IDocumentLibrary documents, ISarPipeline pipeline, ICurrentUser user,
    IAccessControlService access, IAiUsageRepository usage, KnowledgeIndexer knowledge)
{
    private static readonly string[] ReviewStatuses = EvidenceCodes.ClaimStatuses.All;
    private static readonly string[] Waiting = [EvidenceCodes.SectionClaimStatuses.Queued, EvidenceCodes.SectionClaimStatuses.Running];

    public async Task<SarDocumentResponse> UploadAsync(long accreditationId, string? title, string fileName, byte[] content, CancellationToken ct)
    {
        await evidence.WritableRoundAsync(accreditationId, ct);
        title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(fileName) : title.Trim();
        var document = await documents.UploadAsync(SarResults.Cut(title, 200)!, fileName, content, user.UserId, ct, new DocumentAccess("staff"));
        var now = DateTime.UtcNow;
        var sar = new SarDocument { AccreditationId = accreditationId, DocumentId = document.Id, Status = EvidenceCodes.SarStatuses.Uploaded,
            CreatedBy = user.UserId, CreatedAt = now, UpdatedAt = now };
        try
        {
            sars.Add(sar);
            await sars.SaveAsync(ct);
        }
        catch
        {
            try { await documents.DisableAsync(document.Id, user.UserId, CancellationToken.None); } catch { }
            throw;
        }
        return await GetAsync(accreditationId, sar.Id, ct);
    }

    public async Task<IReadOnlyList<SarDocumentResponse>> ListAsync(long accreditationId, CancellationToken ct)
    {
        await evidence.ReadableRoundAsync(accreditationId, ct);
        return await sars.ListAsync(accreditationId, ct);
    }

    public async Task<SarDocumentResponse> GetAsync(long accreditationId, long sarId, CancellationToken ct)
    {
        await evidence.ReadableRoundAsync(accreditationId, ct);
        return await sars.FindResponseAsync(accreditationId, sarId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy SAR.");
    }

    // The original file, for the pages the text cannot show (layout, a table read badly). Same readers as the SAR text.
    public async Task<(SourceDocumentInfo Document, byte[] Content)> ReadOriginalAsync(long accreditationId, long sarId, CancellationToken ct)
    {
        await evidence.ReadableRoundAsync(accreditationId, ct);
        var sar = await sars.FindAsync(accreditationId, sarId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy SAR.");
        var document = await documents.FindAsync(sar.DocumentId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy file SAR.");
        if (document.DisabledAt != null) throw new DocumentException(410, "File SAR đã bị vô hiệu hóa.");
        return (document, await documents.ReadAsync(document.Id, ct));
    }

    // --- Outline and its mapping to AUN-QA (steps 2–3)

    public async Task<IReadOnlyList<SarOutlineNodeResponse>> OutlineAsync(long accreditationId, long sarId, CancellationToken ct)
    {
        var (_, codes) = await ReadableAsync(accreditationId, sarId, ct);
        return (await sars.NodesAsync(sarId, false, ct)).Select(n => Node(n, codes)).ToArray();
    }

    public async Task<SarOutlineNodeResponse> MapNodeAsync(long accreditationId, long sarId, long nodeId, MapOutlineNodeRequest request, CancellationToken ct)
    {
        var (_, codes, framework) = await MappableAsync(accreditationId, sarId, ct);
        var node = (await sars.NodesAsync(sarId, true, ct)).SingleOrDefault(n => n.Id == nodeId) ?? throw new AccreditationNotFoundException("Không tìm thấy mục.");
        var kind = request.Kind?.Trim().ToLowerInvariant();
        long? criterionId = null, requirementId = null;
        if (kind == EvidenceCodes.OutlineKinds.Requirement)
        {
            // The criterion follows from the requirement; a requirement of another framework is refused.
            var requirement = framework.FirstOrDefault(r => r.RequirementId == request.RequirementId);
            (criterionId, requirementId) = (requirement?.CriterionId, requirement?.RequirementId);
        }
        else if (kind == EvidenceCodes.OutlineKinds.Criterion)
            criterionId = framework.FirstOrDefault(r => r.CriterionId == request.CriterionId)?.CriterionId;
        else if (request.CriterionId is not null || request.RequirementId is not null)
            (criterionId, requirementId) = (request.CriterionId, request.RequirementId);
        if (SarOutlineRules.Problem(kind, criterionId, requirementId) is string problem)
            throw new AccreditationValidationException("Ghép mục không hợp lệ.", new Dictionary<string, string[]> { ["kind"] = [problem] });
        Review(node, kind!, criterionId, requirementId);
        await sars.SaveAsync(ct);
        return Node(node, codes);
    }

    // Accepts the suggestion of every node not reviewed yet whose confidence is at least the threshold (default: high only).
    public async Task<IReadOnlyList<SarOutlineNodeResponse>> AcceptSuggestionsAsync(long accreditationId, long sarId, AcceptSuggestionsRequest request,
        CancellationToken ct)
    {
        var (_, codes, _) = await MappableAsync(accreditationId, sarId, ct);
        var minimum = Math.Clamp(request.MinConfidence ?? SarOutlineRules.HighConfidence, 0, 1);
        var nodes = await sars.NodesAsync(sarId, true, ct);
        foreach (var node in nodes.Where(n => n.Kind is null && n.Confidence >= minimum - 1e-9))
            Review(node, node.SuggestedKind, node.SuggestedCriterionId, node.SuggestedRequirementId);
        await sars.SaveAsync(ct);
        return nodes.Select(n => Node(n, codes)).ToArray();
    }

    public async Task<SarDocumentResponse> ConfirmOutlineAsync(long accreditationId, long sarId, CancellationToken ct)
    {
        _ = await MappableAsync(accreditationId, sarId, ct);
        if (SarOutlineRules.NotReady((await sars.NodesAsync(sarId, false, ct)).Select(n => n.Kind).ToArray()) is string problem)
            throw new AccreditationConflictException("outline_not_ready", problem);
        if (!await sars.MoveAsync(sarId, [EvidenceCodes.SarStatuses.Outlined], EvidenceCodes.SarStatuses.Cutting, ct))
            throw new AccreditationConflictException("sar_processing", "SAR không còn ở bước ghép mục lục.");
        return await GetAsync(accreditationId, sarId, ct);
    }

    // Back to the mapping after a cut: only while no claim exists (a reviewed claim pins its section). A SAR cut before the
    // outline step existed has no outline yet: it is read first.
    public async Task<SarDocumentResponse> ReopenOutlineAsync(long accreditationId, long sarId, CancellationToken ct)
    {
        await evidence.WritableRoundAsync(accreditationId, ct);
        _ = await ReadableAsync(accreditationId, sarId, ct);
        if (await sars.HasClaimsAsync(sarId, ct))
            throw new AccreditationConflictException("sar_has_claims", "SAR đã có claim; không ghép lại mục lục được. Hãy tải SAR lên lại.");
        var next = (await sars.NodesAsync(sarId, false, ct)).Count > 0 ? EvidenceCodes.SarStatuses.Outlined : EvidenceCodes.SarStatuses.Uploaded;
        await sars.InTransactionAsync(async () =>
        {
            if (!await sars.MoveAsync(sarId, [EvidenceCodes.SarStatuses.Sectioned, EvidenceCodes.SarStatuses.Failed], next, ct))
                throw new AccreditationConflictException("sar_processing", "Chỉ ghép lại được SAR đã cắt xong hoặc bị lỗi.");
            await sars.DeleteSectionsAsync(sarId, ct);
        }, ct);
        // The old cut leaves the knowledge base; the next confirmed cut is indexed again.
        var reopened = await sars.FindAsync(accreditationId, sarId, ct);
        if (reopened is not null) await knowledge.RevokeAsync(reopened.DocumentId, ct);
        return await GetAsync(accreditationId, sarId, ct);
    }

    // --- Sections (step 5)

    public async Task<IReadOnlyList<SarSectionResponse>> SectionsAsync(long accreditationId, long sarId, CancellationToken ct)
    {
        var (_, codes) = await ReadableAsync(accreditationId, sarId, ct);
        return (await sars.SectionsAsync(sarId, ct)).Select(s => Section(s, codes, false)).ToArray();
    }

    public async Task<SarSectionResponse> SectionAsync(long accreditationId, long sarId, long sectionId, CancellationToken ct)
    {
        var (_, codes) = await ReadableAsync(accreditationId, sarId, ct);
        var section = await sars.SectionWithBlocksAsync(sarId, sectionId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy phần SAR.");
        return Section(section, codes, true);
    }

    public async Task<(byte[] Content, string ContentType)> BlockImageAsync(long accreditationId, long sarId, long blockId, CancellationToken ct)
    {
        _ = await ReadableAsync(accreditationId, sarId, ct);
        return await sars.BlockImageAsync(sarId, blockId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy hình.");
    }

    // --- AI claims per section, on request (step 6)

    public async Task<SarSectionResponse> AnalyzeAsync(long accreditationId, long sarId, long sectionId, CancellationToken ct)
    {
        await evidence.WritableRoundAsync(accreditationId, ct);
        var (_, codes) = await ReadableAsync(accreditationId, sarId, ct);
        var section = (await sars.SectionsAsync(sarId, ct)).SingleOrDefault(s => s.Id == sectionId) ?? throw new AccreditationNotFoundException("Không tìm thấy phần SAR.");
        var configuration = await pipeline.ConfigurationAsync(ct);
        if (!configuration.ClaimsConfigured)
            throw new AccreditationAiException(503, "Cần cấu hình LLM_API_KEY cho AI service trước khi phân tích SAR bằng AI. "
                + (configuration.Error ?? ""));
        if (section.ClaimsStatus is not null && Waiting.Contains(section.ClaimsStatus))
            throw new AccreditationConflictException("section_processing", "Phần SAR này đang được AI phân tích.");
        if (!await sars.QueueClaimsAsync(sarId, [sectionId], ct))
            throw new AccreditationConflictException("sar_not_ready", "SAR chưa cắt xong theo mục lục, chưa phân tích được.");
        return Section((await sars.SectionsAsync(sarId, ct)).Single(s => s.Id == sectionId), codes, false);
    }

    public async Task<IReadOnlyList<SarClaimResponse>> ClaimsAsync(long accreditationId, long sarId, long? requirementId, string? status, CancellationToken ct)
    {
        var (_, codes) = await ReadableAsync(accreditationId, sarId, ct);
        status = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToLowerInvariant();
        if (status != null && !ReviewStatuses.Contains(status))
            throw new AccreditationValidationException("Bộ lọc không hợp lệ.", new Dictionary<string, string[]> { ["status"] = ["Trạng thái claim không hợp lệ."] });
        return (await sars.ClaimsAsync(sarId, requirementId, status, ct)).Select(c => Claim(c, codes)).ToArray();
    }

    // accepted / rejected by a reviewer, or back to proposed. Proposed claims are regenerated by the next analysis of their section.
    public async Task<SarClaimResponse> ReviewAsync(long accreditationId, long sarId, long claimId, ReviewClaimRequest request, CancellationToken ct)
    {
        await evidence.WritableRoundAsync(accreditationId, ct);
        var (_, codes) = await ReadableAsync(accreditationId, sarId, ct);
        var status = request.Status?.Trim().ToLowerInvariant();
        if (status is null || !ReviewStatuses.Contains(status))
            throw new AccreditationValidationException("Trạng thái không hợp lệ.", new Dictionary<string, string[]> { ["status"] = ["Chọn accepted, rejected hoặc proposed."] });
        var claim = await sars.ClaimAsync(sarId, claimId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy claim.");
        var section = (await sars.SectionsAsync(sarId, ct)).Single(s => s.Id == claim.SectionId);
        if (section.ClaimsStatus is not null && Waiting.Contains(section.ClaimsStatus))
            throw new AccreditationConflictException("sar_processing", "Phần SAR của claim này đang được AI phân tích. Hãy chờ xử lý xong.");
        claim.Status = status;
        claim.ReviewedBy = status == EvidenceCodes.ClaimStatuses.Proposed ? null : user.UserId;
        claim.UpdatedAt = DateTime.UtcNow;
        await sars.SaveAsync(ct);
        return (await sars.ClaimsAsync(sarId, null, null, ct)).Where(c => c.Id == claimId).Select(c => Claim(c, codes)).Single();
    }

    // --- AI SAR check against the rubric (runs with the claims of each analysed section)

    // The rubric of a framework: the project's checkpoints per requirement, with the guide's diagnostic questions.
    public async Task<IReadOnlyList<RubricCheckpointInfo>> CheckpointsAsync(long frameworkId, CancellationToken ct)
    {
        if (!await access.CanReadFrameworkAsync(frameworkId, ct)) throw new AccreditationForbiddenException("Không có quyền xem bộ tiêu chí này.");
        return await sars.CheckpointsAsync(frameworkId, ct);
    }

    // Queues every section not analysed yet (or failed, or without a finished rubric check) and records the requirements the
    // SAR has no part for as checked: every checkpoint missing, without calling the model.
    public async Task<SarAnalyzeAllResponse> AnalyzeAllAsync(long accreditationId, long sarId, CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        _ = await ReadableAsync(accreditationId, sarId, ct);
        var configuration = await pipeline.ConfigurationAsync(ct);
        if (!configuration.ClaimsConfigured)
            throw new AccreditationAiException(503, "Cần cấu hình LLM_API_KEY cho AI service trước khi phân tích SAR bằng AI. " + (configuration.Error ?? ""));
        var sections = await sars.SectionsAsync(sarId, ct);
        if (sections.Count == 0) throw new AccreditationConflictException("sar_not_ready", "SAR chưa cắt xong theo mục lục, chưa phân tích được.");
        var checks = (await sars.ChecksAsync(sarId, null, ct)).ToDictionary(c => c.RequirementId);
        var queue = sections.Where(s => s.ClaimsStatus is null or EvidenceCodes.SectionClaimStatuses.Failed
                || s.ClaimsStatus == EvidenceCodes.SectionClaimStatuses.Done && s.RequirementId is long r
                    && (!checks.TryGetValue(r, out var c) || c.Status is EvidenceCodes.CheckStatuses.Failed or EvidenceCodes.CheckStatuses.NoSection))
            .Select(s => s.Id).ToArray();
        if (queue.Length > 0 && !await sars.QueueClaimsAsync(sarId, queue, ct))
            throw new AccreditationConflictException("sar_not_ready", "SAR chưa cắt xong theo mục lục, chưa phân tích được.");

        var rubric = await sars.CheckpointsAsync(round.FrameworkId, ct);
        var covered = sections.Select(s => s.RequirementId).OfType<long>().ToHashSet();
        var absent = rubric.GroupBy(c => c.RequirementId).Where(g => !covered.Contains(g.Key)).ToArray();
        foreach (var group in absent)
        {
            var now = DateTime.UtcNow;
            var check = await sars.CheckAsync(sarId, group.Key, ct);
            if (check is null)
            {
                check = new SarRequirementCheck { SarId = sarId, RequirementId = group.Key, CreatedAt = now };
                sars.Add(check);
            }
            check.Status = EvidenceCodes.CheckStatuses.NoSection;
            check.SectionId = null;
            check.Error = null;
            check.Model = null;
            check.PromptVersion = null;
            check.InputSha256 = null;
            check.DroppedQuotes = 0;
            check.RubricVersion = group.First().RubricVersion;
            check.UpdatedAt = now;
            // The check first: its findings take their school from the stored check (SchoolData.GuardAsync).
            await sars.SaveAsync(ct);
            foreach (var checkpoint in group)
            {
                var row = check.Findings.SingleOrDefault(f => f.CheckpointId == checkpoint.Id);
                if (row is null) check.Findings.Add(row = new SarCheckpointFinding { CheckpointId = checkpoint.Id });
                row.AiStatus = EvidenceCodes.FindingStatuses.Missing;
                row.AiRationale = "SAR không có mục nào được ghép với yêu cầu này.";
                row.Quotes = "[]";
                row.UpdatedAt = now;
            }
            await sars.SaveAsync(ct);
        }
        return new SarAnalyzeAllResponse(queue.Length, absent.Length, await GetAsync(accreditationId, sarId, ct));
    }

    public async Task<IReadOnlyList<SarRequirementCheckResponse>> ChecksAsync(long accreditationId, long sarId, long? requirementId, CancellationToken ct)
    {
        var round = await evidence.ReadableRoundAsync(accreditationId, ct);
        var (_, codes) = await ReadableAsync(accreditationId, sarId, ct);
        var rubric = (await sars.CheckpointsAsync(round.FrameworkId, ct)).ToDictionary(c => c.Id);
        return (await sars.ChecksAsync(sarId, requirementId, ct)).Select(c => Check(c, codes, rubric)).ToArray();
    }

    // The reviewer's verdict, kept apart from the AI's; null status falls back to the AI's verdict.
    public async Task<SarRequirementCheckResponse> ReviewFindingAsync(long accreditationId, long sarId, long findingId, ReviewFindingRequest request,
        CancellationToken ct)
    {
        await evidence.WritableRoundAsync(accreditationId, ct);
        var status = string.IsNullOrWhiteSpace(request.Status) ? null : request.Status.Trim().ToLowerInvariant();
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        var errors = new Dictionary<string, string[]>();
        if (status != null && !EvidenceCodes.FindingStatuses.Reviewer.Contains(status)) errors["status"] = ["Chọn addressed, partial hoặc missing."];
        if (note?.Length > 1000) errors["note"] = ["Ghi chú tối đa 1000 ký tự."];
        if (errors.Count > 0) throw new AccreditationValidationException("Kết luận của người duyệt không hợp lệ.", errors);
        _ = await ReadableAsync(accreditationId, sarId, ct);
        var finding = await sars.FindingAsync(sarId, findingId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy ý kiểm tra.");
        finding.ReviewerStatus = status;
        finding.ReviewerNote = status is null ? null : note;
        finding.ReviewedBy = status is null ? null : user.UserId;
        finding.ReviewedAt = status is null ? null : DateTime.UtcNow;
        finding.UpdatedAt = DateTime.UtcNow;
        await sars.SaveAsync(ct);
        return (await ChecksAsync(accreditationId, sarId, finding.Check.RequirementId, ct)).Single();
    }

    // Every requirement of the round's framework with its check (if any) and the section text, for review and evaluation.
    public async Task<SarCheckExport> ExportAsync(long accreditationId, long sarId, CancellationToken ct)
    {
        var round = await evidence.ReadableRoundAsync(accreditationId, ct);
        var (_, codes) = await ReadableAsync(accreditationId, sarId, ct);
        var framework = await sars.FrameworkAsync(round.FrameworkId, ct);
        var rubric = (await sars.CheckpointsAsync(round.FrameworkId, ct)).ToDictionary(c => c.Id);
        var checks = (await sars.ChecksAsync(sarId, null, ct)).ToDictionary(c => c.RequirementId);
        var sections = (await sars.SectionsAsync(sarId, ct)).Where(s => s.RequirementId is not null).ToDictionary(s => s.RequirementId!.Value);
        return new SarCheckExport(sarId, accreditationId, DateTime.UtcNow, framework.Select(r =>
        {
            var check = checks.GetValueOrDefault(r.RequirementId);
            var response = check is null ? null : Check(check, codes, rubric);
            return new SarCheckExportRequirement(r.RequirementId, r.RequirementCode, r.Statement, check?.Status, check?.Model, check?.PromptVersion,
                check?.RubricVersion, check?.DroppedQuotes ?? 0, sections.GetValueOrDefault(r.RequirementId)?.Text, response?.Findings ?? []);
        }).ToArray());
    }

    public async Task<IReadOnlyList<AiUsageSummary>> UsageAsync(long accreditationId, long? sarId, CancellationToken ct)
    {
        await evidence.ReadableRoundAsync(accreditationId, ct);
        return await usage.SummaryAsync(accreditationId, sarId, ct);
    }

    private static SarRequirementCheckResponse Check(SarRequirementCheck c, Codes codes, IReadOnlyDictionary<long, RubricCheckpointInfo> rubric)
    {
        var findings = c.Findings.Where(f => rubric.ContainsKey(f.CheckpointId)).OrderBy(f => rubric[f.CheckpointId].Ordinal).Select(f =>
        {
            var checkpoint = rubric[f.CheckpointId];
            return new SarCheckpointFindingResponse(f.Id, f.CheckpointId, checkpoint.Code, checkpoint.Ordinal, checkpoint.Text, f.AiStatus, f.AiRationale,
                JsonSerializer.Deserialize<RubricQuote[]>(f.Quotes, JsonSerializerOptions.Web) ?? [], f.ReviewerStatus, f.ReviewerNote, f.ReviewedBy,
                f.ReviewedAt, RubricRules.Effective(f.AiStatus, f.ReviewerStatus));
        }).ToArray();
        var counts = RubricRules.Count(findings.Select(f => f.EffectiveStatus));
        return new SarRequirementCheckResponse(c.Id, c.RequirementId, codes.Requirements.GetValueOrDefault(c.RequirementId, "?"), c.SectionId, c.Status,
            c.Model, c.PromptVersion, c.RubricVersion, c.DroppedQuotes, c.Error, c.UpdatedAt,
            new GapRubricSummary(counts.Total, counts.Addressed, counts.Partial, counts.Missing, counts.Unclear, findings.Count(f => f.ReviewerStatus != null),
                c.Status), findings);
    }

    // Retry of a failed run, from where it stopped: sections still waiting for the AI, a finished cut, a confirmed mapping
    // (cut again), an open mapping, or the outline.
    public async Task<SarDocumentResponse> ProcessAsync(long accreditationId, long sarId, CancellationToken ct)
    {
        await evidence.WritableRoundAsync(accreditationId, ct);
        var (sar, _) = await ReadableAsync(accreditationId, sarId, ct);
        var nodes = await sars.NodesAsync(sarId, false, ct);
        var sections = await sars.SectionsAsync(sarId, ct);
        var next = SarOutlineRules.ResumeAt(sections.Count > 0, sections.Any(s => s.ClaimsStatus is not null && Waiting.Contains(s.ClaimsStatus)),
            nodes.Select(n => n.Kind).ToArray());
        if (!await sars.MoveAsync(sarId, [EvidenceCodes.SarStatuses.Failed], next, ct))
            throw new AccreditationConflictException("sar_processing", "Chỉ xử lý lại được SAR bị lỗi.");
        return await GetAsync(accreditationId, sarId, ct);
    }

    private void Review(SarOutlineNode node, string kind, long? criterionId, long? requirementId)
    {
        node.Kind = kind;
        node.CriterionId = criterionId;
        node.RequirementId = requirementId;
        node.ReviewedBy = user.UserId;
        node.ReviewedAt = DateTime.UtcNow;
    }

    private async Task<(SarDocument Sar, Codes Codes, IReadOnlyList<SarFrameworkRequirement> Framework)> MappableAsync(long accreditationId, long sarId,
        CancellationToken ct)
    {
        await evidence.WritableRoundAsync(accreditationId, ct);
        var round = await evidence.ReadableRoundAsync(accreditationId, ct);
        var sar = await sars.FindAsync(accreditationId, sarId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy SAR.");
        if (sar.Status != EvidenceCodes.SarStatuses.Outlined)
            throw new AccreditationConflictException("sar_not_outlined", "SAR không ở bước ghép mục lục.");
        var framework = await sars.FrameworkAsync(round.FrameworkId, ct);
        return (sar, CodesOf(framework), framework);
    }

    private async Task<(SarDocument Sar, Codes Codes)> ReadableAsync(long accreditationId, long sarId, CancellationToken ct)
    {
        var round = await evidence.ReadableRoundAsync(accreditationId, ct);
        var sar = await sars.FindAsync(accreditationId, sarId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy SAR.");
        return (sar, CodesOf(await sars.FrameworkAsync(round.FrameworkId, ct)));
    }

    private static Codes CodesOf(IReadOnlyList<SarFrameworkRequirement> framework) =>
        new(framework.GroupBy(r => r.CriterionId).ToDictionary(g => g.Key, g => g.First().CriterionCode), framework.ToDictionary(r => r.RequirementId, r => r.RequirementCode));

    private static string? CodeOf(Codes codes, long? criterionId, long? requirementId) =>
        requirementId is long r ? codes.Requirements.GetValueOrDefault(r) : criterionId is long c ? codes.Criteria.GetValueOrDefault(c) : null;

    private static SarOutlineNodeResponse Node(SarOutlineNode n, Codes codes) => new(n.Id, n.Ordinal, n.Level, n.Title, n.Locator, n.SuggestedKind,
        n.SuggestedCriterionId, n.SuggestedRequirementId, CodeOf(codes, n.SuggestedCriterionId, n.SuggestedRequirementId), n.Confidence, n.SuggestionReason,
        n.Kind, n.CriterionId, n.RequirementId, CodeOf(codes, n.CriterionId, n.RequirementId), n.ReviewedBy, n.ReviewedAt);

    private static SarSectionResponse Section(SarSection s, Codes codes, bool full) => new(s.Id, codes.Criteria.GetValueOrDefault(s.CriterionId, "?"),
        s.RequirementId, s.RequirementId is long r ? codes.Requirements.GetValueOrDefault(r) : null, s.Heading,
        s.Text.Length <= 300 ? s.Text : s.Text[..300] + "…", s.Text.Length, s.LocatorStart, s.LocatorEnd, s.Ordinal, s.Claims.Count,
        s.FigureCount, s.TableCount, s.ClaimsStatus, s.ClaimsError,
        full ? s.Blocks.OrderBy(b => b.Ordinal).Select(b => new SarBlockResponse(b.Id, b.Ordinal, b.Kind, b.Text,
            b.Rows is null ? null : JsonSerializer.Deserialize<string[][]>(b.Rows), b.ContentType, b.Label, b.Locator)).ToArray() : null,
        full ? s.Text : null);

    private static SarClaimResponse Claim(SarClaim c, Codes codes) => new(c.Id, c.SectionId, c.Ordinal, c.Text, c.Quote,
        c.RequirementLinks.Select(l => codes.Requirements.GetValueOrDefault(l.RequirementId, "?")).Order(StringComparer.Ordinal).ToArray(),
        c.CitedCodes, c.LmsTopics, c.Status, c.Model, c.ReviewedBy,
        c.EvidenceLinks.OrderBy(l => l.EvidenceId).Select(l => new SarClaimEvidenceInfo(l.EvidenceId, l.Evidence.Kind, l.Evidence.Code,
            l.Evidence.Title, l.Evidence.Status, l.Relation, l.Source, l.Confirmed)).ToArray());

    private sealed record Codes(IReadOnlyDictionary<long, string> Criteria, IReadOnlyDictionary<long, string> Requirements);
}
