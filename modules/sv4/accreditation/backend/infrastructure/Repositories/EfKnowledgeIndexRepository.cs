using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class EfKnowledgeIndexRepository(AccreditationDbContext db) : IKnowledgeIndexRepository
{
    private static readonly TimeSpan LeaseTime = TimeSpan.FromMinutes(15);
    private const int MaxAttempts = 3;

    public async Task<IReadOnlyList<KnowledgeJob>> JobsAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct) =>
        await db.KnowledgeJobs.AsNoTracking().Where(j => documentIds.Contains(j.DocumentId)).ToListAsync(ct);

    public async Task EnqueueAsync(Guid documentId, string sourceKind, bool forceOcr, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (await Requeue(documentId, sourceKind, forceOcr, now, ct) > 0) return;
        db.KnowledgeJobs.Add(new KnowledgeJob { DocumentId = documentId, SourceKind = sourceKind, Status = KnowledgeCodes.Statuses.Queued,
            ForceOcr = forceOcr, UpdatedAt = now });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // Queued concurrently by another request: re-queue that row instead.
            db.ChangeTracker.Clear();
            await Requeue(documentId, sourceKind, forceOcr, now, ct);
        }
    }

    private Task<int> Requeue(Guid documentId, string sourceKind, bool forceOcr, DateTime now, CancellationToken ct) =>
        db.KnowledgeJobs.Where(j => j.DocumentId == documentId).ExecuteUpdateAsync(s => s
            .SetProperty(j => j.Status, KnowledgeCodes.Statuses.Queued).SetProperty(j => j.SourceKind, sourceKind).SetProperty(j => j.ForceOcr, forceOcr)
            .SetProperty(j => j.Error, (string?)null).SetProperty(j => j.Attempts, 0).SetProperty(j => j.Lease, (Guid?)null)
            .SetProperty(j => j.LeaseUntil, (DateTime?)null).SetProperty(j => j.UpdatedAt, now), ct);

    public async Task RevokeAsync(Guid documentId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.KnowledgeJobs.Where(j => j.DocumentId == documentId).ExecuteUpdateAsync(s => s
            .SetProperty(j => j.Status, KnowledgeCodes.Statuses.Disabled).SetProperty(j => j.ChunkCount, 0).SetProperty(j => j.Lease, (Guid?)null)
            .SetProperty(j => j.LeaseUntil, (DateTime?)null).SetProperty(j => j.UpdatedAt, DateTime.UtcNow), ct);
        await db.KnowledgeChunks.Where(c => c.DocumentId == documentId).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<KnowledgeJob?> ClaimAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        // A crash leaves a lease; recovery is bounded, never an unbounded paid retry loop.
        await db.KnowledgeJobs.Where(j => j.Status == KnowledgeCodes.Statuses.Processing && j.LeaseUntil < now && j.Attempts >= MaxAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, KnowledgeCodes.Statuses.Failed)
                .SetProperty(j => j.Error, "Xử lý bị gián đoạn nhiều lần. Hãy thử lại.").SetProperty(j => j.Lease, (Guid?)null), ct);
        var candidate = await db.KnowledgeJobs.AsNoTracking()
            .Where(j => j.Status == KnowledgeCodes.Statuses.Queued || j.Status == KnowledgeCodes.Statuses.Processing && j.LeaseUntil < now && j.Attempts < MaxAttempts)
            .OrderBy(j => j.UpdatedAt).Select(j => (Guid?)j.DocumentId).FirstOrDefaultAsync(ct);
        if (candidate is not Guid id) return null;
        var lease = Guid.NewGuid();
        var taken = await db.KnowledgeJobs.Where(j => j.DocumentId == id && (j.Status == KnowledgeCodes.Statuses.Queued
                || j.Status == KnowledgeCodes.Statuses.Processing && j.LeaseUntil < now && j.Attempts < MaxAttempts))
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, KnowledgeCodes.Statuses.Processing).SetProperty(j => j.Lease, lease)
                .SetProperty(j => j.LeaseUntil, now.Add(LeaseTime)).SetProperty(j => j.Attempts, j => j.Attempts + 1).SetProperty(j => j.UpdatedAt, now), ct);
        return taken == 0 ? null : await db.KnowledgeJobs.AsNoTracking().SingleOrDefaultAsync(j => j.DocumentId == id, ct);
    }

    public async Task<bool> CompleteAsync(KnowledgeJob job, IReadOnlyList<KnowledgeIndexChunk> chunks, string model, string pipelineVersion,
        string? warning, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Fence a worker whose lease expired (or whose document was re-queued or revoked) and publish all chunks at once.
        var changed = await db.KnowledgeJobs.Where(j => j.DocumentId == job.DocumentId && j.Lease == job.Lease && j.Status == KnowledgeCodes.Statuses.Processing)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, KnowledgeCodes.Statuses.Ready).SetProperty(j => j.ChunkCount, chunks.Count)
                .SetProperty(j => j.Dimensions, chunks[0].Embedding.Length).SetProperty(j => j.Model, model).SetProperty(j => j.PipelineVersion, pipelineVersion)
                .SetProperty(j => j.Warning, warning).SetProperty(j => j.Error, (string?)null).SetProperty(j => j.Lease, (Guid?)null)
                .SetProperty(j => j.LeaseUntil, (DateTime?)null).SetProperty(j => j.UpdatedAt, DateTime.UtcNow), ct);
        if (changed == 0) return false;
        await db.KnowledgeChunks.Where(c => c.DocumentId == job.DocumentId).ExecuteDeleteAsync(ct);
        // The job tracked: the tenancy guard then takes every chunk's school from it instead of one query per chunk.
        _ = await db.KnowledgeJobs.SingleAsync(j => j.DocumentId == job.DocumentId, ct);
        db.KnowledgeChunks.AddRange(chunks);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
        return true;
    }

    public Task FailAsync(KnowledgeJob job, string message, CancellationToken ct) =>
        db.KnowledgeJobs.Where(j => j.DocumentId == job.DocumentId && j.Lease == job.Lease && j.Status == KnowledgeCodes.Statuses.Processing)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, KnowledgeCodes.Statuses.Failed).SetProperty(j => j.Error, message.Length <= 500 ? message : message[..500])
                .SetProperty(j => j.Lease, (Guid?)null).SetProperty(j => j.LeaseUntil, (DateTime?)null).SetProperty(j => j.UpdatedAt, DateTime.UtcNow), ct);

    private IQueryable<KnowledgeIndexChunk> ReadyChunks(IReadOnlyCollection<Guid> documentIds) =>
        db.KnowledgeChunks.AsNoTracking().Where(c => documentIds.Contains(c.DocumentId)
            && db.KnowledgeJobs.Any(j => j.DocumentId == c.DocumentId && j.Status == KnowledgeCodes.Statuses.Ready));

    public async Task<IReadOnlyList<KnowledgeIndexChunk>> ChunkBatchAsync(IReadOnlyCollection<Guid> documentIds, int offset, int take, bool withEmbedding,
        CancellationToken ct)
    {
        var query = ReadyChunks(documentIds).OrderBy(c => c.DocumentId).ThenBy(c => c.Ordinal).Skip(offset).Take(take);
        return withEmbedding ? await query.ToListAsync(ct) : await WithoutEmbedding(query).ToListAsync(ct);
    }

    public Task<KnowledgeIndexChunk?> FindChunkAsync(Guid documentId, int ordinal, CancellationToken ct) =>
        ReadyChunks([documentId]).SingleOrDefaultAsync(c => c.Ordinal == ordinal, ct);

    public async Task<IReadOnlyList<KnowledgeIndexChunk>> SectionAsync(Guid documentId, string locator, CancellationToken ct) =>
        await WithoutEmbedding(ReadyChunks([documentId]).Where(c => c.Locator == locator).OrderBy(c => c.Ordinal)).ToListAsync(ct);

    private static IQueryable<KnowledgeIndexChunk> WithoutEmbedding(IQueryable<KnowledgeIndexChunk> query) =>
        query.Select(c => new KnowledgeIndexChunk { DocumentId = c.DocumentId, Ordinal = c.Ordinal, Text = c.Text, Locator = c.Locator,
            StartOffset = c.StartOffset, Section = c.Section, RequirementCodes = c.RequirementCodes });

    public async Task<IReadOnlyList<KnowledgeSource>> SourcesAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct)
    {
        if (documentIds.Count == 0) return [];
        // School and audience filters of the context apply: documents the caller may not see are simply absent.
        var docs = await db.Set<SourceDocument>().AsNoTracking().Where(d => documentIds.Contains(d.Id))
            .Select(d => new { d.Id, d.Title, d.FileName, d.ContentType, Disabled = d.DisabledAt != null }).ToListAsync(ct);
        var ids = docs.Select(d => d.Id).ToArray();
        var evidence = await db.Evidences.AsNoTracking().Where(e => e.DocumentId != null && ids.Contains(e.DocumentId.Value) && e.Kind == EvidenceCodes.Kinds.Document)
            .Select(e => new { DocumentId = e.DocumentId!.Value, e.Id, e.Code, e.Title, e.Status, e.AccreditationId,
                Requirements = e.RequirementLinks.Where(l => l.Confirmed).Select(l => l.RequirementId).ToList() })
            .ToListAsync(ct);
        var sars = await db.SarDocuments.AsNoTracking().Where(s => ids.Contains(s.DocumentId))
            .Select(s => new { s.DocumentId, s.Id, s.Status, s.AccreditationId, s.CreatedAt }).ToListAsync(ct);
        var rounds = evidence.Select(e => e.AccreditationId).Concat(sars.Select(s => s.AccreditationId)).Distinct().ToArray();
        var programs = await db.ProgramAccreditations.AsNoTracking().Where(a => rounds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.ProgramId, ct);
        var requirementIds = evidence.SelectMany(e => e.Requirements).Distinct().ToArray();
        var codes = await db.AunRequirements.AsNoTracking().Where(r => requirementIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Code, ct);
        return docs.Select(d =>
        {
            var held = evidence.Where(e => e.DocumentId == d.Id).OrderByDescending(e => e.Status == EvidenceCodes.Statuses.Active).ThenByDescending(e => e.Id).FirstOrDefault();
            if (held is not null)
                return new KnowledgeSource(d.Id, d.Title, d.FileName, d.ContentType, d.Disabled, KnowledgeCodes.Kinds.Evidence,
                    !d.Disabled && held.Status == EvidenceCodes.Statuses.Active, held.AccreditationId, programs.GetValueOrDefault(held.AccreditationId),
                    held.Code, held.Title, held.Requirements.Select(r => codes.GetValueOrDefault(r)).OfType<string>().Order(StringComparer.Ordinal).ToArray(), null);
            var sar = sars.Where(s => s.DocumentId == d.Id).OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).FirstOrDefault();
            if (sar is not null)
                return new KnowledgeSource(d.Id, d.Title, d.FileName, d.ContentType, d.Disabled, KnowledgeCodes.Kinds.Sar,
                    !d.Disabled && EvidenceCodes.SarStatuses.Ready.Contains(sar.Status), sar.AccreditationId, programs.GetValueOrDefault(sar.AccreditationId),
                    null, null, [], d.Title);
            return new KnowledgeSource(d.Id, d.Title, d.FileName, d.ContentType, d.Disabled, KnowledgeCodes.Kinds.Document, !d.Disabled,
                null, null, null, null, [], null);
        }).ToArray();
    }

    public async Task<SarIndexInput?> SarForIndexAsync(Guid documentId, CancellationToken ct)
    {
        var sar = await db.SarDocuments.AsNoTracking().Where(s => s.DocumentId == documentId && EvidenceCodes.SarStatuses.Ready.Contains(s.Status))
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).FirstOrDefaultAsync(ct);
        if (sar is null) return null;
        var title = await db.Set<SourceDocument>().AsNoTracking().Where(d => d.Id == documentId).Select(d => d.Title).SingleAsync(ct);
        var sections = await db.SarSections.AsNoTracking().Where(s => s.SarId == sar.Id).OrderBy(s => s.Ordinal)
            .Select(s => new { s.Id, s.CriterionId, s.RequirementId, s.Heading }).ToListAsync(ct);
        var sectionIds = sections.Select(s => s.Id).ToArray();
        var blocks = (await db.SarBlocks.AsNoTracking().Where(b => sectionIds.Contains(b.SectionId)).OrderBy(b => b.SectionId).ThenBy(b => b.Ordinal)
                .Select(b => new { b.SectionId, b.Kind, b.Text, b.Rows, b.Label, b.Locator }).ToListAsync(ct))
            .GroupBy(b => b.SectionId).ToDictionary(g => g.Key, g => g.Select(b => new KnowledgeChunking.Block(b.Kind, b.Text, b.Rows, b.Label, b.Locator)).ToArray());
        var criterionIds = sections.Select(s => s.CriterionId).Distinct().ToArray();
        var criteria = await db.AunCriteria.AsNoTracking().Where(c => criterionIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Code, ct);
        var requirementIds = sections.Select(s => s.RequirementId).OfType<long>().Distinct().ToArray();
        var requirements = await db.AunRequirements.AsNoTracking().Where(r => requirementIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Code, ct);
        return new SarIndexInput(sar.Id, title, sections.Select(s => new KnowledgeChunking.Section(
            s.RequirementId is long r ? requirements.GetValueOrDefault(r) : null, criteria.GetValueOrDefault(s.CriterionId, "?"), s.Heading,
            blocks.GetValueOrDefault(s.Id) ?? [])).ToArray());
    }
}
