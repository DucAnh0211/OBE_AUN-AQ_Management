using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Knowledge.Application;
using ObeAunQa.Modules.Knowledge.Domain;
namespace ObeAunQa.Modules.Knowledge.Infrastructure;

/// <summary>
/// Chatbot search over the SV4 knowledge base index (contract docs/meeting-notes/2026-11-28-contract-knowledge-base-sv4-sv5.md,
/// step 2). IKnowledgeIndex returns only ready documents the caller may still cite: school, audience, the programme of an
/// evidence or a SAR, and revocation are applied there, so this class only maps the contract onto the search types.
/// </summary>
public sealed class IndexKnowledgeSearchRepository(IKnowledgeIndex index) : IKnowledgeSearchRepository
{
    public async Task<IReadOnlyList<IngestionJob>> JobsAsync(Guid[] ids, CancellationToken ct) =>
        (await index.DocumentsAsync(ids, ct)).Select(d => new IngestionJob
        {
            DocumentId = d.DocumentId, Status = "ready", Model = d.EmbeddingModel, Dimensions = d.Dimensions,
            ChunkCount = d.ChunkCount, PipelineVersion = d.PipelineVersion,
        }).ToArray();

    public async Task<IReadOnlyList<KnowledgeChunk>> ChunkBatchAsync(Guid[] ids, int offset, CancellationToken ct) =>
        (await index.ChunkBatchAsync(ids, offset, ct)).Select(c => Chunk(c, c.Embedding)).ToArray();

    public async Task<KnowledgeChunk?> FindChunkAsync(Guid id, int ordinal, CancellationToken ct) =>
        await index.FindChunkAsync(id, ordinal, ct) is { } chunk ? Chunk(chunk, chunk.Embedding) : null;

    // The source viewer stitches a page from these by StartOffset; it needs no embeddings.
    public async Task<IReadOnlyList<KnowledgeChunk>> SectionAsync(Guid id, string locator, CancellationToken ct) =>
        (await index.SectionAsync(id, locator, ct)).OrderBy(c => c.StartOffset).ThenBy(c => c.Ordinal).Select(c => Chunk(c, [])).ToArray();

    private static KnowledgeChunk Chunk(IndexedChunk c, float[] embedding) => new()
    {
        DocumentId = c.DocumentId, Ordinal = c.Ordinal, Text = c.Text, Locator = c.Locator, StartOffset = c.StartOffset, Embedding = embedding,
    };
}
