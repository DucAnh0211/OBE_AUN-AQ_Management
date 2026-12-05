namespace ObeAunQa.Modules.Accreditation.Application;

// Public SV4 contract for the knowledge base page (SV5): index state, queue / retry, revoke, chunk preview.
// Evidence and SARs are queued and revoked by SV4 itself; this is for general documents and manual retries.
public interface IKnowledgeIngestion
{
    Task<IndexStatus?> StatusAsync(Guid documentId, CancellationToken ct);

    Task<IReadOnlyList<IndexStatus>> StatusesAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct);

    Task QueueAsync(Guid documentId, bool forceOcr, CancellationToken ct);

    Task RevokeAsync(Guid documentId, CancellationToken ct);

    // 20 per page, of a ready document; without embeddings.
    Task<IReadOnlyList<IndexedChunk>> ChunksAsync(Guid documentId, int page, CancellationToken ct);
}
