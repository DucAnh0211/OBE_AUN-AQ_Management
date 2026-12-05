using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class EfGapRepository(AccreditationDbContext db) : IGapRepository
{
    public async Task<IReadOnlyList<GapCriterion>> CriteriaAsync(long frameworkId, CancellationToken ct) =>
        await db.AunCriteria.AsNoTracking().Where(c => c.FrameworkId == frameworkId).OrderBy(c => c.DisplayOrder)
            .Select(c => new GapCriterion(c.Id, c.Code, c.DisplayOrder,
                c.AunCriterionTranslations.Where(t => t.LanguageCode == "vi").Select(t => t.Title).FirstOrDefault()
                ?? c.AunCriterionTranslations.Where(t => t.LanguageCode == "en").Select(t => t.Title).FirstOrDefault()
                ?? c.Code))
            .ToListAsync(ct);

    public Task<long?> LatestReadySarAsync(long accreditationId, CancellationToken ct) =>
        db.SarDocuments.AsNoTracking().Where(s => s.AccreditationId == accreditationId && EvidenceCodes.SarStatuses.Ready.Contains(s.Status))
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).Select(s => (long?)s.Id).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<GapClaim>> ClaimsAsync(long sarId, CancellationToken ct) =>
        (await db.SarClaims.AsNoTracking().Where(c => c.SarId == sarId)
            .Select(c => new { c.Id, c.Status, Requirements = c.RequirementLinks.Select(l => l.RequirementId).ToList(),
                Evidence = c.EvidenceLinks.Select(l => new { l.EvidenceId, l.Confirmed }).ToList() })
            .AsSplitQuery().ToListAsync(ct))
        .Select(c => new GapClaim(c.Id, c.Status, c.Requirements, c.Evidence.Select(l => new GapLink(l.EvidenceId, l.Confirmed)).ToArray())).ToArray();

    public async Task<IReadOnlyList<GapEvidence>> EvidenceAsync(long accreditationId, CancellationToken ct) =>
        (await db.Evidences.AsNoTracking().Where(e => e.AccreditationId == accreditationId)
            .Select(e => new { e.Id, e.Kind, e.Status, e.LmsSource, Links = e.RequirementLinks.Select(l => new { l.RequirementId, l.Confirmed }).ToList() })
            .AsSplitQuery().ToListAsync(ct))
        .Select(e => new GapEvidence(e.Id, e.Kind, e.Status, e.LmsSource, e.Links.Select(l => new GapLink(l.RequirementId, l.Confirmed)).ToArray())).ToArray();

    public async Task<IReadOnlyList<GapRubricRow>> RubricAsync(long sarId, CancellationToken ct) =>
        (await db.SarRequirementChecks.AsNoTracking().Where(c => c.SarId == sarId)
            .Select(c => new { c.RequirementId, c.Status, Findings = c.Findings.Select(f => new { f.AiStatus, f.ReviewerStatus }).ToList() })
            .ToListAsync(ct))
        .Select(c => new GapRubricRow(c.RequirementId, c.Status, c.Findings.Count,
            c.Findings.Select(f => RubricRules.Effective(f.AiStatus, f.ReviewerStatus)).ToArray(), c.Findings.Count(f => f.ReviewerStatus != null)))
        .ToArray();
}
