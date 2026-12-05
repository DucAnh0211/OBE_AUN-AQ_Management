using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class EfEvidenceRepository(AccreditationDbContext db) : IEvidenceRepository
{
    private IQueryable<Evidence> Graph => db.Evidences
        .Include(e => e.RequirementLinks)
        .Include(e => e.ClaimLinks)
        .Include(e => e.CourseLinks)
        .AsSplitQuery();

    public Task<ProgramAccreditation?> FindRoundAsync(long accreditationId, CancellationToken ct) =>
        db.ProgramAccreditations.AsNoTracking().Include(a => a.Framework).SingleOrDefaultAsync(a => a.Id == accreditationId, ct);

    public Task<Evidence?> FindAsync(long accreditationId, long id, bool tracking, CancellationToken ct) =>
        (tracking ? Graph : Graph.AsNoTracking()).SingleOrDefaultAsync(e => e.Id == id && e.AccreditationId == accreditationId, ct);

    public Task<Evidence?> FindLiveByCodeAsync(long accreditationId, string code, CancellationToken ct) =>
        Graph.SingleOrDefaultAsync(e => e.AccreditationId == accreditationId && e.Code == code
            && (e.Status == EvidenceCodes.Statuses.Active || e.Status == EvidenceCodes.Statuses.Temporary), ct);

    public async Task<IReadOnlyList<Evidence>> LiveLmsAsync(long accreditationId, string source, CancellationToken ct) =>
        await Graph.Where(e => e.AccreditationId == accreditationId && e.Kind == EvidenceCodes.Kinds.LmsData
            && e.LmsSource == source && e.Status == EvidenceCodes.Statuses.Active).ToListAsync(ct);

    public Task<string?> PayloadAsync(long accreditationId, long id, CancellationToken ct) =>
        db.Evidences.AsNoTracking().Where(e => e.Id == id && e.AccreditationId == accreditationId).Select(e => e.Payload).SingleOrDefaultAsync(ct);

    public async Task<(IReadOnlyList<Evidence> Items, long Total)> SearchAsync(long accreditationId, EvidenceSearchFilter filter, int page, int pageSize, CancellationToken ct)
    {
        var query = db.Evidences.AsNoTracking().Where(e => e.AccreditationId == accreditationId);
        if (filter.Status == null)
            query = query.Where(e => e.Status == EvidenceCodes.Statuses.Active || e.Status == EvidenceCodes.Statuses.Temporary);
        else if (filter.Status != "all") query = query.Where(e => e.Status == filter.Status);
        if (filter.Kind == EvidenceCodes.Kinds.Real) query = query.Where(e => e.Kind != EvidenceCodes.Kinds.SarExcerpt);
        else if (filter.Kind != null) query = query.Where(e => e.Kind == filter.Kind);
        if (filter.Code != null) query = query.Where(e => e.Code == filter.Code);
        if (filter.DocType != null) query = query.Where(e => e.DocType == filter.DocType || e.DocType == null && e.AiDocType == filter.DocType);
        if (filter.RequirementId is long requirement) query = query.Where(e => e.RequirementLinks.Any(l => l.RequirementId == requirement));
        if (filter.ProgramCourseId is long course) query = query.Where(e => e.CourseLinks.Any(l => l.ProgramCourseId == course));
        foreach (var term in (filter.Search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(8))
        {
            var pattern = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(e => EF.Functions.ILike(e.Title, pattern) || EF.Functions.ILike(e.Code ?? "", pattern)
                || EF.Functions.ILike(e.Summary ?? "", pattern) || EF.Functions.ILike(e.ExcerptText ?? "", pattern)
                || EF.Functions.ILike(e.AiSummary ?? "", pattern));
        }
        var total = await query.LongCountAsync(ct);
        var items = await query.Include(e => e.RequirementLinks).Include(e => e.ClaimLinks).Include(e => e.CourseLinks).AsSplitQuery()
            .OrderBy(e => e.Code == null).ThenBy(e => e.Code).ThenBy(e => e.Title).ThenBy(e => e.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyDictionary<long, string>> RequirementCodesAsync(long frameworkId, CancellationToken ct) =>
        await db.AunRequirements.AsNoTracking().Where(r => r.Criterion.FrameworkId == frameworkId).ToDictionaryAsync(r => r.Id, r => r.Code, ct);

    public async Task<IReadOnlyDictionary<Guid, string>> FileNamesAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct) =>
        documentIds.Count == 0 ? new Dictionary<Guid, string>()
            : await db.Set<SourceDocument>().AsNoTracking().Where(d => documentIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.FileName, ct);

    public Task<bool> ClaimBelongsToRoundAsync(long claimId, long accreditationId, CancellationToken ct) =>
        db.SarClaims.AnyAsync(c => c.Id == claimId && db.SarDocuments.Any(s => s.Id == c.SarId && s.AccreditationId == accreditationId), ct);

    public async Task<IReadOnlyList<EvidenceExpectationInfo>> ExpectationsAsync(long frameworkId, CancellationToken ct) =>
        await db.AunEvidenceExpectations.AsNoTracking().Where(e => e.Criterion.FrameworkId == frameworkId)
            .OrderBy(e => e.Criterion.DisplayOrder).ThenBy(e => e.DisplayOrder)
            .Select(e => new EvidenceExpectationInfo(e.Id, e.CriterionId, e.Criterion.Code, e.Title, e.Kind, e.LmsSource, e.SourcePage, e.DisplayOrder))
            .ToListAsync(ct);

    public void Add(Evidence evidence) => db.Evidences.Add(evidence);

    public Task SaveAsync(CancellationToken ct) => Translate(() => db.SaveChangesAsync(ct));

    public async Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var result = await action();
        await SaveAsync(ct);
        await Translate(() => tx.CommitAsync(ct));
        return result;
    }

    private static async Task Translate(Func<Task> save)
    {
        try { await save(); }
        catch (PostgresException pg) when (pg.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            throw new AccreditationConflictException("concurrent_update", "Dữ liệu vừa được người khác thay đổi. Hãy tải lại rồi thử lại.");
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            throw pg.ConstraintName == "evidences_code_uq"
                ? new AccreditationConflictException("evidence_code_exists", "Mã minh chứng đã được dùng cho một minh chứng còn hiệu lực trong đợt này.")
                : new AccreditationConflictException("evidence_link_exists", "Liên kết này đã tồn tại.");
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            throw new AccreditationConflictException("concurrent_update", "Dữ liệu vừa được người khác thay đổi. Hãy tải lại rồi thử lại.");
        }
    }
}
