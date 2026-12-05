namespace ObeAunQa.Modules.Accreditation.Application;

// Public SV4 contract for the SV5 search (knowledge base RAG: SV4 ingests, SV5 searches and answers). Every method applies
// the caller's access: school, audience (students never see staff documents), the programme of an evidence or a SAR, and
// revocation (disabled source, disabled evidence, SAR outline reopened).
public interface IKnowledgeIndex
{
    Task<IReadOnlyList<IndexedDocument>> DocumentsAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct);

    // Ordered by (DocumentId, Ordinal), at most 128 per batch, of ready and citable documents only.
    Task<IReadOnlyList<IndexedChunk>> ChunkBatchAsync(IReadOnlyCollection<Guid> documentIds, int offset, CancellationToken ct);

    Task<IndexedChunk?> FindChunkAsync(Guid documentId, int ordinal, CancellationToken ct);

    // The chunks at the same place (page, or SAR part) of a document, to widen the context of a hit; without embeddings.
    Task<IReadOnlyList<IndexedChunk>> SectionAsync(Guid documentId, string locator, CancellationToken ct);

    // Checked right before answering: which sources may still be cited by the caller.
    Task<IReadOnlySet<Guid>> CitableAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct);
}
