using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Application;

// Persistence of the knowledge base index (SV4-internal; SV5 reads through IKnowledgeIndex).
public interface IKnowledgeIndexRepository
{
    Task<IReadOnlyList<KnowledgeJob>> JobsAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct);

    // Queues (or re-queues) a document; a running job is fenced off by its lease and its result discarded.
    Task EnqueueAsync(Guid documentId, string sourceKind, bool forceOcr, CancellationToken ct);

    // Status disabled and chunks removed; nothing happens for a document never indexed.
    Task RevokeAsync(Guid documentId, CancellationToken ct);

    // One queued (or expired) job with a fresh lease; a job interrupted three times fails.
    Task<KnowledgeJob?> ClaimAsync(CancellationToken ct);

    // Publishes all chunks atomically, only while the lease is held; false when it was lost.
    Task<bool> CompleteAsync(KnowledgeJob job, IReadOnlyList<KnowledgeIndexChunk> chunks, string model, string pipelineVersion, string? warning,
        CancellationToken ct);

    Task FailAsync(KnowledgeJob job, string message, CancellationToken ct);

    Task<IReadOnlyList<KnowledgeIndexChunk>> ChunkBatchAsync(IReadOnlyCollection<Guid> documentIds, int offset, int take, bool withEmbedding,
        CancellationToken ct);

    Task<KnowledgeIndexChunk?> FindChunkAsync(Guid documentId, int ordinal, CancellationToken ct);

    Task<IReadOnlyList<KnowledgeIndexChunk>> SectionAsync(Guid documentId, string locator, CancellationToken ct);

    // Kind, liveness and label parts of the given source documents, as visible to the current user.
    Task<IReadOnlyList<KnowledgeSource>> SourcesAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct);

    // The SAR a SAR document is indexed from (the newest cut SAR on that file) with its sections and blocks.
    Task<SarIndexInput?> SarForIndexAsync(Guid documentId, CancellationToken ct);
}
