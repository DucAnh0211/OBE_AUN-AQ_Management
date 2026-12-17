using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

public sealed class EfSelfAssessmentRepository(AccreditationDbContext db) : ISelfAssessmentRepository
{
    public async Task<IReadOnlyList<SelfAssessmentSummary>> ListAsync(long accreditationId, CancellationToken ct) =>
        await db.SelfAssessmentReports.AsNoTracking().Where(r => r.AccreditationId == accreditationId)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Select(r => new SelfAssessmentSummary(r.Id, r.Title, r.Status, r.VersionId, r.CreatedAt, r.CreatedBy, r.ApprovedAt,
                r.Sections.Count(),
                r.Sections.Count(s => s.Content != null),
                r.Sections.Count(s => s.Status == SelfAssessmentRules.SectionStatuses.Approved),
                r.EvidenceId))
            .ToListAsync(ct);

    public async Task<SelfAssessmentReport?> FindAsync(long accreditationId, long reportId, bool tracking, CancellationToken ct)
    {
        var query = db.SelfAssessmentReports.Include(r => r.Sections).Where(r => r.Id == reportId && r.AccreditationId == accreditationId);
        var report = await (tracking ? query : query.AsNoTracking()).SingleOrDefaultAsync(ct);
        if (report != null) report.Sections = report.Sections.OrderBy(s => s.DisplayOrder).ThenBy(s => s.Id).ToList();
        return report;
    }

    public async Task<long> AddAsync(SelfAssessmentReport report, CancellationToken ct)
    {
        db.SelfAssessmentReports.Add(report);
        await db.SaveChangesAsync(ct);
        return report.Id;
    }

    public async Task DeleteAsync(SelfAssessmentReport report, CancellationToken ct)
    {
        db.SelfAssessmentReports.Remove(report);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            throw new AccreditationConflictException("report_section_changed", "Tiêu chuẩn này vừa được người khác cập nhật. Hãy tải lại rồi sửa tiếp.");
        }
    }

    public async Task<IReadOnlyDictionary<long, (string Title, string? Code, string Kind)>> EvidenceAsync(long accreditationId,
        IReadOnlyCollection<long> ids, CancellationToken ct) =>
        ids.Count == 0 ? new Dictionary<long, (string, string?, string)>()
            : (await db.Evidences.AsNoTracking().Where(e => e.AccreditationId == accreditationId && ids.Contains(e.Id))
                .Select(e => new { e.Id, e.Title, e.Code, e.Kind }).ToListAsync(ct))
                .ToDictionary(e => e.Id, e => (e.Title, e.Code, e.Kind));
}
