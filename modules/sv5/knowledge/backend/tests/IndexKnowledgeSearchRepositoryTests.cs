using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Knowledge.Infrastructure;
namespace ObeAunQa.Modules.Knowledge.Tests;

public sealed class IndexKnowledgeSearchRepositoryTests
{
    private static readonly Guid Sar = Guid.NewGuid();

    [Fact]
    public async Task JobsAreTheReadyDocumentsOfTheIndexWithTheirEmbeddingModel()
    {
        var index = new FakeIndex();
        var jobs = await new IndexKnowledgeSearchRepository(index).JobsAsync([Sar, Guid.NewGuid()], default);
        var job = Assert.Single(jobs);
        Assert.Equal((Sar, "ready", "text-embedding-3-small", 1536, 2, "sv4-sar-structure/1"),
            (job.DocumentId, job.Status, job.Model, job.Dimensions, job.ChunkCount, job.PipelineVersion));
    }

    [Fact]
    public async Task ChunksKeepTextLocatorOffsetAndEmbedding()
    {
        var repository = new IndexKnowledgeSearchRepository(new FakeIndex());
        var batch = await repository.ChunkBatchAsync([Sar], 0, default);
        Assert.Equal(new[] { 0, 1 }, batch.Select(c => c.Ordinal));
        Assert.Equal(("Chuẩn đầu ra theo Bloom", "Trang 12", 0, 3), (batch[0].Text, batch[0].Locator, batch[0].StartOffset, batch[0].Embedding.Length));
        var found = await repository.FindChunkAsync(Sar, 1, default);
        Assert.NotNull(found); Assert.Equal(("được phổ biến", 25), (found.Text, found.StartOffset));
        Assert.Null(await repository.FindChunkAsync(Sar, 9, default));
    }

    [Fact]
    public async Task SectionIsOrderedByOffsetWithoutEmbeddings()
    {
        var section = await new IndexKnowledgeSearchRepository(new FakeIndex()).SectionAsync(Sar, "Trang 12", default);
        Assert.Equal(new[] { 0, 25 }, section.Select(c => c.StartOffset));
        Assert.All(section, c => Assert.Empty(c.Embedding));
    }

    private sealed class FakeIndex : IKnowledgeIndex
    {
        private static readonly IndexedChunk[] Chunks =
        [
            new(Sar, 0, "Chuẩn đầu ra theo Bloom", "Trang 12", 0, [0.1f, 0.2f, 0.3f], "Tiêu chí 1.1", ["1.1"]),
            new(Sar, 1, "được phổ biến", "Trang 12", 25, [0.4f, 0.5f, 0.6f], "Tiêu chí 1.1", ["1.1"]),
        ];

        // Only the SAR is ready and citable; any other id is dropped, as the real index does.
        public Task<IReadOnlyList<IndexedDocument>> DocumentsAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<IndexedDocument>>(documentIds.Contains(Sar)
                ? [new(Sar, "SAR KHMT", "sar.pdf", "sar", "text-embedding-3-small", 1536, 2, "sv4-sar-structure/1",
                    new("SAR · SAR KHMT", null, [], 1, 1, "KHMT"))]
                : []);
        public Task<IReadOnlyList<IndexedChunk>> ChunkBatchAsync(IReadOnlyCollection<Guid> documentIds, int offset, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<IndexedChunk>>(Chunks.Where(c => documentIds.Contains(c.DocumentId)).Skip(offset).Take(128).ToArray());
        public Task<IndexedChunk?> FindChunkAsync(Guid documentId, int ordinal, CancellationToken ct) =>
            Task.FromResult(Chunks.SingleOrDefault(c => c.DocumentId == documentId && c.Ordinal == ordinal));
        // Returned out of order on purpose: the adapter must sort by offset for the source viewer.
        public Task<IReadOnlyList<IndexedChunk>> SectionAsync(Guid documentId, string locator, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<IndexedChunk>>(Chunks.Where(c => c.DocumentId == documentId && c.Locator == locator).Reverse().ToArray());
        public Task<IReadOnlySet<Guid>> CitableAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlySet<Guid>>(documentIds.Where(id => id == Sar).ToHashSet());
    }
}
