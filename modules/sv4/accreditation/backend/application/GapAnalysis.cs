using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Application;

// Pure UC24 computation over the three-layer graph of one accreditation round. Layer 1 → 3 edges count on their own,
// so a requirement the SAR is silent about still shows the data it has (data_only) or that nothing exists (empty).
public static class GapAnalysis
{
    public static (GapSummary Summary, IReadOnlyList<GapCriterionReport> Criteria) Build(
        IReadOnlyList<GapCriterion> criteria,
        IReadOnlyList<SarFrameworkRequirement> requirements,
        IReadOnlyList<EvidenceExpectationInfo> expectations,
        IReadOnlyList<GapClaim> claims,
        IReadOnlyList<GapEvidence> evidence,
        IReadOnlyList<GapRubricRow>? rubric = null)
    {
        // The SAR check per requirement is reported next to the gap status, never mixed into it: the four statuses stay
        // a matter of claims and evidence, the checkpoints show how completely the SAR text answers the requirement.
        var checks = (rubric ?? []).ToDictionary(r => r.RequirementId);
        GapRubricSummary? Rubric(long requirementId)
        {
            if (!checks.TryGetValue(requirementId, out var row)) return null;
            var counts = RubricRules.Count(row.Effective);
            return new GapRubricSummary(counts.Total, counts.Addressed, counts.Partial, counts.Missing, counts.Unclear, row.Reviewed, row.Status);
        }
        var live = evidence.Where(e => EvidenceGapRules.IsLive(e.Status)).ToDictionary(e => e.Id);
        var counted = claims.Where(c => c.Status != EvidenceCodes.ClaimStatuses.Rejected).ToArray();
        var lmsPresent = live.Values.Where(e => e.Kind == EvidenceCodes.Kinds.LmsData && e.LmsSource != null)
            .Select(e => e.LmsSource!).ToHashSet(StringComparer.Ordinal);

        var rows = requirements.Select(r =>
        {
            var claimsOf = counted.Where(c => c.RequirementIds.Contains(r.RequirementId)).ToArray();
            // Every (evidence, confirmed) pair that reaches this requirement: directly, or through one of its claims.
            var reach = live.Values.SelectMany(e => e.Requirements.Where(l => l.TargetId == r.RequirementId).Select(l => (Evidence: e, l.Confirmed)))
                .Concat(claimsOf.SelectMany(c => c.Evidence.Where(l => live.ContainsKey(l.TargetId)).Select(l => (Evidence: live[l.TargetId], l.Confirmed))))
                .ToArray();
            var real = reach.Where(x => EvidenceGapRules.IsReal(x.Evidence.Kind)).ToArray();
            var distinct = real.Select(x => x.Evidence).DistinctBy(e => e.Id).ToArray();
            var status = EvidenceGapRules.Classify(claimsOf.Length > 0, real.Any(x => x.Confirmed), real.Length > 0);
            return (r, new GapRequirementReport(r.RequirementId, r.RequirementCode, r.Statement, status,
                claimsOf.Length, claimsOf.Count(c => c.Status == EvidenceCodes.ClaimStatuses.Accepted),
                distinct.Count(e => e.Kind == EvidenceCodes.Kinds.Document), distinct.Count(e => e.Kind == EvidenceCodes.Kinds.LmsData),
                reach.Where(x => x.Evidence.Kind == EvidenceCodes.Kinds.SarExcerpt).Select(x => x.Evidence.Id).Distinct().Count(),
                real.Count(x => !x.Confirmed), Rubric(r.RequirementId)));
        }).ToArray();

        var report = criteria.OrderBy(c => c.DisplayOrder).Select(c => new GapCriterionReport(c.Id, c.Code, c.Title,
            expectations.Where(e => e.CriterionId == c.Id).OrderBy(e => e.DisplayOrder).Select(e => new GapExpectationStatus(e.Id, e.Title, e.Kind,
                e.LmsSource, e.SourcePage, e.LmsSource == null ? "manual" : lmsPresent.Contains(e.LmsSource) ? "present" : "missing")).ToArray(),
            rows.Where(x => x.r.CriterionId == c.Id).OrderBy(x => x.r.RequirementOrder).Select(x => x.Item2).ToArray())).ToArray();

        var all = rows.Select(x => x.Item2).ToArray();
        int Count(string status) => all.Count(r => r.Status == status);
        var summary = new GapSummary(all.Length, Count(EvidenceGapRules.Covered), Count(EvidenceGapRules.SarOnly), Count(EvidenceGapRules.DataOnly),
            Count(EvidenceGapRules.Empty), all.Length == 0 ? 0 : Math.Round(100m * Count(EvidenceGapRules.Covered) / all.Length, 1, MidpointRounding.AwayFromZero),
            counted.Length,
            live.Values.Count(e => e.Kind == EvidenceCodes.Kinds.Document), live.Values.Count(e => e.Kind == EvidenceCodes.Kinds.LmsData),
            live.Values.Count(e => e.Kind == EvidenceCodes.Kinds.SarExcerpt), all.Sum(r => r.PendingReview));
        var finished = all.Select(r => r.Rubric)
            .Where(r => r?.CheckStatus is EvidenceCodes.CheckStatuses.Done or EvidenceCodes.CheckStatuses.NoSection).Select(r => r!).ToArray();
        summary = summary with { RubricChecked = finished.Length, CheckpointsTotal = finished.Sum(r => r.Total),
            CheckpointsAddressed = finished.Sum(r => r.Addressed), CheckpointsPartial = finished.Sum(r => r.Partial),
            CheckpointsUnclear = finished.Sum(r => r.Unclear) };
        return (summary, report);
    }
}
