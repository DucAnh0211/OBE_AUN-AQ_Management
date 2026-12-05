using System.Diagnostics;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.Modules.Curriculum.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Application;

// UC24 dossier tracking and the AI Evidence Assistant ("kiểm tra thiếu minh chứng", "gợi ý minh chứng phù hợp",
// "gợi ý tài liệu cần bổ sung").
public sealed class GapService(
    EvidenceService evidence,
    IEvidenceRepository evidenceRepository,
    IGapRepository gaps,
    ISarRepository sars,
    ISarPipeline pipeline,
    CurriculumService curriculum,
    IAiUsageRepository usage,
    ICurrentUser user)
{
    // Evidence offered to the model as possible matches: the best pre-ranked ones only, to keep the prompt small.
    private const int MaxCandidates = 40;

    public async Task<GapReport> ReportAsync(long accreditationId, CancellationToken ct)
    {
        var round = await evidence.ReadableRoundAsync(accreditationId, ct);
        var program = await curriculum.GetProgramAsync(round.ProgramId, ct);
        var sarId = await gaps.LatestReadySarAsync(accreditationId, ct);
        var (summary, criteria) = await BuildAsync(round.Id, round.FrameworkId, sarId, ct);
        return new GapReport(round.Id, round.ProgramId, program.Code, program.Name, round.FrameworkId, round.Framework.Code, round.Framework.Version,
            round.Status, round.AssessedOn, sarId is long id ? await sars.FindResponseAsync(accreditationId, id, ct) : null, summary, criteria);
    }

    // Costs an LLM call, so it is limited to school admins (and the global admin); the result is advice, never stored.
    public async Task<SuggestionResult> SuggestAsync(long accreditationId, long requirementId, CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        var sarId = await gaps.LatestReadySarAsync(accreditationId, ct);
        var (_, criteria) = await BuildAsync(round.Id, round.FrameworkId, sarId, ct);
        var criterion = criteria.SingleOrDefault(c => c.Requirements.Any(r => r.Id == requirementId))
            ?? throw new AccreditationNotFoundException("Tiêu chí không thuộc bộ AUN-QA của đợt kiểm định.");
        var requirement = criterion.Requirements.Single(r => r.Id == requirementId);

        var claimsOf = sarId is long sar
            ? (await sars.ClaimsAsync(sar, requirementId, null, ct)).Where(c => c.Status != EvidenceCodes.ClaimStatuses.Rejected).ToArray()
            : [];
        var claims = claimsOf.Select(c => c.Text).Take(60).ToArray();
        var linked = (await evidenceRepository.SearchAsync(accreditationId, new EvidenceSearchFilter(RequirementId: requirementId), 1, 200, ct)).Items
            .Select(e => new SuggestionEvidence(e.Title, e.Kind)).ToArray();
        var checkpoints = (await sars.CheckpointsAsync(round.FrameworkId, ct)).Where(c => c.RequirementId == requirementId).Select(c => c.Text).ToArray();
        var expectations = criterion.Expectations.Select(e => e.Title).ToArray();

        // Real evidence of the round that reaches the requirement neither directly nor through one of its claims.
        var reached = claimsOf.SelectMany(c => c.EvidenceLinks.Select(l => l.EvidenceId)).ToHashSet();
        var store = (await evidenceRepository.SearchAsync(accreditationId, new EvidenceSearchFilter(Kind: EvidenceCodes.Kinds.Real), 1, 500, ct)).Items
            .Where(e => !reached.Contains(e.Id) && e.RequirementLinks.All(l => l.RequirementId != requirementId)).ToDictionary(e => e.Id);
        var ranked = EvidenceMatchRules.Rank(store.Values.Select(e => new EvidenceMatchRules.Candidate(e.Id, e.Title, e.DocType ?? e.AiDocType,
            e.Summary ?? e.AiSummary)), [requirement.Statement, .. checkpoints, .. expectations], MaxCandidates);
        var candidates = ranked.Select(id => store[id]).Select(e => new SuggestionCandidate(e.Id, e.Title, e.Kind, e.DocType ?? e.AiDocType,
            SarResults.Cut(e.Summary ?? e.AiSummary, 800))).ToArray();

        var configuration = await pipeline.ConfigurationAsync(ct);
        if (!configuration.ClaimsConfigured)
            throw new AccreditationAiException(503, configuration.Error ?? "Chưa cấu hình LLM cho trợ lý minh chứng.");
        try
        {
            var watch = Stopwatch.StartNew();
            var result = await pipeline.SuggestAsync(new SuggestionRequest(requirement.Code, requirement.Statement, criterion.Code, criterion.Title,
                requirement.Status, expectations, claims, linked, checkpoints, candidates), ct);
            watch.Stop();
            var spent = SarResults.Usage(result.Usage);
            await usage.RecordAsync(new AiUsageRecord { AccreditationId = accreditationId, SarId = sarId, RequirementId = requirementId,
                Operation = EvidenceCodes.AiOperations.Suggestions, Model = SarResults.Cut(result.Model ?? "", 120),
                PromptVersion = SarResults.Cut(result.PromptVersion ?? "", 60), InputTokens = spent.InputTokens, OutputTokens = spent.OutputTokens,
                Calls = spent.Calls, DurationMs = (int)Math.Min(int.MaxValue, watch.ElapsedMilliseconds), CreatedBy = user.UserId,
                CreatedAt = DateTime.UtcNow }, ct);
            return Check(result, expectations.ToHashSet(StringComparer.Ordinal), candidates.ToDictionary(c => c.Id));
        }
        catch (AiServiceException e) { throw new AccreditationAiException(e.StatusCode, e.Message); }
    }

    private async Task<(GapSummary, IReadOnlyList<GapCriterionReport>)> BuildAsync(long accreditationId, long frameworkId, long? sarId, CancellationToken ct) =>
        GapAnalysis.Build(await gaps.CriteriaAsync(frameworkId, ct), await sars.FrameworkAsync(frameworkId, ct),
            await evidenceRepository.ExpectationsAsync(frameworkId, ct),
            sarId is long id ? await gaps.ClaimsAsync(id, ct) : [], await gaps.EvidenceAsync(accreditationId, ct),
            sarId is long checkedSar ? await gaps.RubricAsync(checkedSar, ct) : []);

    // The AI service already filters; the module still refuses malformed advice. A match must be one of the offered candidates.
    public static SuggestionResult Check(SuggestionResult result, IReadOnlySet<string> expectations, IReadOnlyDictionary<long, SuggestionCandidate> candidates)
    {
        if (result.Suggestions is null || result.Suggestions.Count > 10 || (result.Matches?.Count ?? 0) > 10 || string.IsNullOrWhiteSpace(result.Model))
            throw new AccreditationAiException(502, "Trợ lý minh chứng trả kết quả không hợp lệ.");
        return result with
        {
            Suggestions = result.Suggestions.Where(s => s.Title is { Length: > 0 and <= 300 } && s.Reason is { Length: > 0 and <= 1000 }
                    && s.Kind is EvidenceCodes.Kinds.Document or EvidenceCodes.Kinds.LmsData)
                .Select(s => s with { Expectation = s.Expectation != null && expectations.Contains(s.Expectation) ? s.Expectation : null }).ToArray(),
            Matches = (result.Matches ?? []).Where(m => candidates.ContainsKey(m.EvidenceId) && m.Reason is { Length: > 0 and <= 1000 })
                .DistinctBy(m => m.EvidenceId).Select(m => m with { Title = candidates[m.EvidenceId].Title }).ToArray(),
            Usage = null,
        };
    }
}
