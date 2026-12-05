using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class EfSarRepository(AccreditationDbContext db) : ISarRepository
{
    private static readonly TimeSpan LeaseTime = TimeSpan.FromMinutes(20);
    private const int MaxAttempts = 3;
    private static readonly string[] Running = EvidenceCodes.SarStatuses.Running;

    public async Task<IReadOnlyList<SarFrameworkRequirement>> FrameworkAsync(long frameworkId, CancellationToken ct) =>
        await db.AunRequirements.AsNoTracking().Where(r => r.Criterion.FrameworkId == frameworkId)
            .OrderBy(r => r.Criterion.DisplayOrder).ThenBy(r => r.DisplayOrder)
            .Select(r => new SarFrameworkRequirement(r.CriterionId, r.Criterion.Code, r.Criterion.DisplayOrder, r.Id, r.Code, r.DisplayOrder,
                r.AunRequirementTranslations.Where(t => t.LanguageCode == "vi").Select(t => t.Statement).FirstOrDefault()
                ?? r.AunRequirementTranslations.Where(t => t.LanguageCode == "en").Select(t => t.Statement).FirstOrDefault()
                ?? r.Code,
                r.Criterion.AunCriterionTranslations.Where(t => t.LanguageCode == "vi").Select(t => t.Title).FirstOrDefault()
                ?? r.Criterion.AunCriterionTranslations.Where(t => t.LanguageCode == "en").Select(t => t.Title).FirstOrDefault()
                ?? "",
                r.AunRequirementTranslations.Where(t => t.LanguageCode == "en").Select(t => t.Statement).FirstOrDefault(),
                r.Criterion.AunCriterionTranslations.Where(t => t.LanguageCode == "en").Select(t => t.Title).FirstOrDefault()))
            .ToListAsync(ct);

    private IQueryable<SarDocumentResponse> Responses(IQueryable<SarDocument> query) =>
        from s in query
        join d in db.Set<SourceDocument>() on s.DocumentId equals d.Id
        select new SarDocumentResponse(s.Id, s.AccreditationId, s.DocumentId, d.Title, d.FileName, s.Status, s.Model, s.PromptVersion,
            s.Error, s.Warning, s.Attempts, s.OutlineSource,
            db.SarOutlineNodes.Count(x => x.SarId == s.Id),
            db.SarOutlineNodes.Count(x => x.SarId == s.Id && x.Kind == null),
            db.SarSections.Count(x => x.SarId == s.Id),
            db.SarClaims.Count(x => x.SarId == s.Id),
            db.SarClaims.Count(x => x.SarId == s.Id && x.Status == EvidenceCodes.ClaimStatuses.Proposed),
            s.CreatedBy, s.CreatedAt, s.UpdatedAt,
            db.KnowledgeJobs.Where(j => j.DocumentId == s.DocumentId).Select(j => j.Status).FirstOrDefault());

    // Sorted after loading: EF cannot order by a member of the projected record, and a round has only a few SARs.
    public async Task<IReadOnlyList<SarDocumentResponse>> ListAsync(long accreditationId, CancellationToken ct) =>
        (await Responses(db.SarDocuments.AsNoTracking().Where(s => s.AccreditationId == accreditationId)).ToListAsync(ct))
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).ToArray();

    public Task<SarDocumentResponse?> FindResponseAsync(long accreditationId, long sarId, CancellationToken ct) =>
        Responses(db.SarDocuments.AsNoTracking().Where(s => s.Id == sarId && s.AccreditationId == accreditationId)).SingleOrDefaultAsync(ct);

    public Task<SarDocument?> FindAsync(long accreditationId, long sarId, CancellationToken ct) =>
        db.SarDocuments.AsNoTracking().SingleOrDefaultAsync(s => s.Id == sarId && s.AccreditationId == accreditationId, ct);

    public async Task<IReadOnlyList<SarOutlineNode>> NodesAsync(long sarId, bool tracked, CancellationToken ct)
    {
        var query = db.SarOutlineNodes.Where(n => n.SarId == sarId);
        return await (tracked ? query : query.AsNoTracking()).OrderBy(n => n.Ordinal).ToListAsync(ct);
    }

    public Task DeleteNodesAsync(long sarId, CancellationToken ct) => db.SarOutlineNodes.Where(n => n.SarId == sarId).ExecuteDeleteAsync(ct);

    public async Task<IReadOnlyList<SarSection>> SectionsAsync(long sarId, CancellationToken ct) =>
        await db.SarSections.AsNoTracking().Include(s => s.Claims).Where(s => s.SarId == sarId).OrderBy(s => s.Ordinal).ToListAsync(ct);

    // Blocks without their image bytes: pictures are served one by one.
    public async Task<SarSection?> SectionWithBlocksAsync(long sarId, long sectionId, CancellationToken ct)
    {
        var section = await db.SarSections.AsNoTracking().Include(s => s.Claims).SingleOrDefaultAsync(s => s.Id == sectionId && s.SarId == sarId, ct);
        if (section is null) return null;
        var blocks = await db.SarBlocks.AsNoTracking().Where(b => b.SectionId == sectionId).OrderBy(b => b.Ordinal)
            .Select(b => new SarBlock { Id = b.Id, SectionId = b.SectionId, Ordinal = b.Ordinal, Kind = b.Kind, Text = b.Text, Rows = b.Rows,
                ContentType = b.ContentType, Label = b.Label, Locator = b.Locator })
            .ToListAsync(ct);
        section.Blocks = blocks;
        return section;
    }

    public async Task<(byte[] Content, string ContentType)?> BlockImageAsync(long sarId, long blockId, CancellationToken ct)
    {
        var block = await db.SarBlocks.AsNoTracking().Where(b => b.Id == blockId && b.Section.SarId == sarId && b.Image != null)
            .Select(b => new { b.Image, b.ContentType }).SingleOrDefaultAsync(ct);
        return block is null ? null : (block.Image!, block.ContentType!);
    }

    public Task DeleteSectionsAsync(long sarId, CancellationToken ct) => db.SarSections.Where(s => s.SarId == sarId).ExecuteDeleteAsync(ct);

    public Task<bool> HasClaimsAsync(long sarId, CancellationToken ct) => db.SarClaims.AnyAsync(c => c.SarId == sarId, ct);

    public async Task<IReadOnlyList<SarClaim>> ClaimsAsync(long sarId, long? requirementId, string? status, CancellationToken ct)
    {
        var query = db.SarClaims.AsNoTracking().Where(c => c.SarId == sarId);
        if (requirementId is long r) query = query.Where(c => c.RequirementLinks.Any(l => l.RequirementId == r));
        if (status != null) query = query.Where(c => c.Status == status);
        return await query.Include(c => c.RequirementLinks).Include(c => c.EvidenceLinks).ThenInclude(l => l.Evidence).AsSplitQuery()
            .OrderBy(c => c.Section.Ordinal).ThenBy(c => c.Ordinal).ToListAsync(ct);
    }

    public Task<SarClaim?> ClaimAsync(long sarId, long claimId, CancellationToken ct) =>
        db.SarClaims.SingleOrDefaultAsync(c => c.Id == claimId && c.SarId == sarId, ct);

    public async Task<IReadOnlyList<SarClaim>> ClaimsWithTopicAsync(long accreditationId, string topic, CancellationToken ct) =>
        await db.SarClaims.Include(c => c.EvidenceLinks)
            .Where(c => c.Status != EvidenceCodes.ClaimStatuses.Rejected && c.LmsTopics.Contains(topic)
                && db.SarDocuments.Any(s => s.Id == c.SarId && s.AccreditationId == accreditationId))
            .ToListAsync(ct);

    public Task DeleteProposedClaimsAsync(long sarId, long sectionId, CancellationToken ct) =>
        db.SarClaims.Where(c => c.SarId == sarId && c.SectionId == sectionId && c.Status == EvidenceCodes.ClaimStatuses.Proposed).ExecuteDeleteAsync(ct);

    public async Task<bool> QueueClaimsAsync(long sarId, IReadOnlyCollection<long> sectionIds, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // A ready SAR moves to "extracting" (an extracting one stays, its runner picks the new sections up).
        var ready = await db.SarDocuments.Where(s => s.Id == sarId && EvidenceCodes.SarStatuses.Ready.Contains(s.Status))
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, EvidenceCodes.SarStatuses.Extracting).SetProperty(s => s.Error, (string?)null)
                .SetProperty(s => s.Attempts, s => s.Status == EvidenceCodes.SarStatuses.Sectioned ? 0 : s.Attempts).SetProperty(s => s.UpdatedAt, now), ct) == 1;
        if (!ready) return false;
        await db.SarSections.Where(s => s.SarId == sarId && sectionIds.Contains(s.Id))
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.ClaimsStatus, EvidenceCodes.SectionClaimStatuses.Queued)
                .SetProperty(s => s.ClaimsError, (string?)null), ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public Task SetClaimsStatusAsync(long sectionId, string status, string? error, CancellationToken ct) =>
        db.SarSections.Where(s => s.Id == sectionId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.ClaimsStatus, status).SetProperty(s => s.ClaimsError, error), ct);

    public async Task<bool> FinishExtractingAsync(SarDocument job, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var queued = new[] { EvidenceCodes.SectionClaimStatuses.Queued, EvidenceCodes.SectionClaimStatuses.Running };
        return await db.SarDocuments.Where(s => s.Id == job.Id && s.Lease == job.Lease
                && !db.SarSections.Any(x => x.SarId == s.Id && x.ClaimsStatus != null && queued.Contains(x.ClaimsStatus)))
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, EvidenceCodes.SarStatuses.Sectioned)
                .SetProperty(s => s.Lease, (Guid?)null).SetProperty(s => s.LeaseUntil, (DateTime?)null).SetProperty(s => s.UpdatedAt, now), ct) == 1;
    }

    public async Task<bool> RenewLeaseAsync(SarDocument job, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var until = now.Add(LeaseTime);
        var renewed = await db.SarDocuments.Where(s => s.Id == job.Id && s.Lease == job.Lease)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.LeaseUntil, until).SetProperty(s => s.UpdatedAt, now), ct) == 1;
        if (renewed) job.LeaseUntil = until;
        return renewed;
    }

    public async Task<bool> MoveAsync(long sarId, IReadOnlyCollection<string> from, string to, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        // A run that still holds a live lease is not interrupted.
        return await db.SarDocuments.Where(s => s.Id == sarId && from.Contains(s.Status) && !(Running.Contains(s.Status) && s.Lease != null && s.LeaseUntil > now))
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, to).SetProperty(s => s.Error, (string?)null)
                .SetProperty(s => s.Attempts, 0).SetProperty(s => s.Lease, (Guid?)null).SetProperty(s => s.LeaseUntil, (DateTime?)null)
                .SetProperty(s => s.UpdatedAt, now), ct) == 1;
    }

    public async Task<SarDocument?> ClaimJobAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await db.SarDocuments.Where(s => Running.Contains(s.Status) && s.Lease != null && s.LeaseUntil < now && s.Attempts >= MaxAttempts)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, EvidenceCodes.SarStatuses.Failed)
                .SetProperty(s => s.Error, "Xử lý bị gián đoạn nhiều lần. Hãy bấm xử lý lại.")
                .SetProperty(s => s.Lease, (Guid?)null).SetProperty(s => s.LeaseUntil, (DateTime?)null).SetProperty(s => s.UpdatedAt, now), ct);
        var candidate = await Ready(now).OrderBy(s => s.UpdatedAt).ThenBy(s => s.Id).Select(s => (long?)s.Id).FirstOrDefaultAsync(ct);
        if (candidate is not long id) return null;
        var lease = Guid.NewGuid();
        var taken = await Ready(now).Where(s => s.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Lease, lease).SetProperty(s => s.LeaseUntil, now.Add(LeaseTime))
                .SetProperty(s => s.Attempts, s => s.Attempts + 1).SetProperty(s => s.UpdatedAt, now), ct);
        return taken == 1 ? await db.SarDocuments.AsNoTracking().SingleAsync(s => s.Id == id && s.Lease == lease, ct) : null;
    }

    public async Task<bool> UpdateJobAsync(SarDocument job, string status, string? error, string? warning, string? model, string? promptVersion,
        bool release, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var lease = release ? null : job.Lease;
        var until = release ? null : job.LeaseUntil;
        return await db.SarDocuments.Where(s => s.Id == job.Id && s.Lease == job.Lease)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, status).SetProperty(s => s.Error, error).SetProperty(s => s.Warning, warning)
                .SetProperty(s => s.Model, model).SetProperty(s => s.PromptVersion, promptVersion)
                .SetProperty(s => s.Lease, lease).SetProperty(s => s.LeaseUntil, until).SetProperty(s => s.UpdatedAt, now), ct) == 1;
    }

    public Task SetOutlineSourceAsync(long sarId, string source, CancellationToken ct) =>
        db.SarDocuments.Where(s => s.Id == sarId).ExecuteUpdateAsync(set => set.SetProperty(s => s.OutlineSource, source), ct);

    public void Add(SarDocument sar) => db.SarDocuments.Add(sar);
    public void Add(SarOutlineNode node) => db.SarOutlineNodes.Add(node);
    public void Add(SarSection section) => db.SarSections.Add(section);
    public async Task AddBlocksAsync(IReadOnlyCollection<SarBlock> blocks, CancellationToken ct)
    {
        db.SarBlocks.AddRange(blocks);
        await db.SaveChangesAsync(ct);
        foreach (var block in blocks) db.Entry(block).State = EntityState.Detached;
    }

    public void Add(SarClaim claim) => db.SarClaims.Add(claim);
    public void Add(SarRequirementCheck check) => db.SarRequirementChecks.Add(check);

    public async Task<IReadOnlyList<RubricCheckpointInfo>> CheckpointsAsync(long frameworkId, CancellationToken ct) =>
        await db.AunRequirementCheckpoints.AsNoTracking().Where(c => c.Requirement.Criterion.FrameworkId == frameworkId)
            .OrderBy(c => c.Requirement.Criterion.DisplayOrder).ThenBy(c => c.Requirement.DisplayOrder).ThenBy(c => c.Ordinal)
            .Select(c => new RubricCheckpointInfo(c.Id, c.RequirementId, c.Requirement.Code, c.Code, c.Ordinal, c.Text, c.TextEn,
                c.Questions, c.QuestionPage, c.RubricVersion))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<SarRequirementCheck>> ChecksAsync(long sarId, long? requirementId, CancellationToken ct)
    {
        var query = db.SarRequirementChecks.AsNoTracking().Include(c => c.Findings).Where(c => c.SarId == sarId);
        if (requirementId is long r) query = query.Where(c => c.RequirementId == r);
        return await query.OrderBy(c => c.RequirementId).ToListAsync(ct);
    }

    public Task<SarRequirementCheck?> CheckAsync(long sarId, long requirementId, CancellationToken ct) =>
        db.SarRequirementChecks.Include(c => c.Findings).SingleOrDefaultAsync(c => c.SarId == sarId && c.RequirementId == requirementId, ct);

    public Task<SarCheckpointFinding?> FindingAsync(long sarId, long findingId, CancellationToken ct) =>
        db.SarCheckpointFindings.Include(f => f.Check).SingleOrDefaultAsync(f => f.Id == findingId && f.Check.SarId == sarId, ct);
    public void Add(Evidence evidence) => db.Evidences.Add(evidence);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    public async Task InTransactionAsync(Func<Task> work, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await work();
        await transaction.CommitAsync(ct);
    }

    private IQueryable<SarDocument> Ready(DateTime now) =>
        db.SarDocuments.Where(s => Running.Contains(s.Status) && (s.Lease == null || s.LeaseUntil < now) && s.Attempts < MaxAttempts);
}
