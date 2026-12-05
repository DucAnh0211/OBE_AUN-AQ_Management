using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Application;

// Knowledge base ingestion (SV4 side of the RAG split): queue and revoke documents as the dossier changes, and turn a
// queued document into chunks with embeddings. Evidence documents are read and chunked like any knowledge base file; a SAR
// is chunked from the sections and blocks a person confirmed. SV5 searches the result through IKnowledgeIndex.
public sealed class KnowledgeIndexer(IKnowledgeIndexRepository repository, IDocumentLibrary documents, ISarPipeline pipeline)
{
    public Task EnqueueAsync(Guid documentId, string sourceKind, CancellationToken ct, bool forceOcr = false) =>
        repository.EnqueueAsync(documentId, sourceKind, forceOcr, ct);

    public Task RevokeAsync(Guid documentId, CancellationToken ct) => repository.RevokeAsync(documentId, ct);

    // Worker step for one claimed job; throws a controlled exception to fail it.
    public async Task ProcessAsync(KnowledgeJob job, string model, CancellationToken ct)
    {
        var source = (await repository.SourcesAsync([job.DocumentId], ct)).SingleOrDefault();
        if (source is null || source.Disabled || !source.Live) throw new DocumentException(410, "Nguồn đã bị vô hiệu hóa hoặc thu hồi.");
        IReadOnlyList<KnowledgeIndexChunk> chunks;
        KnowledgeIndexResult result;
        if (job.SourceKind == KnowledgeCodes.Kinds.Sar)
        {
            var sar = await repository.SarForIndexAsync(job.DocumentId, ct) ?? throw new DocumentException(409, "SAR chưa được cắt theo mục lục.");
            var drafts = KnowledgeChunking.ForSar(sar.Sections);
            if (drafts.Count == 0) throw new DocumentException(422, "SAR không có nội dung chữ để index.");
            result = await pipeline.IndexTextsAsync(new KnowledgeTextsRequest(model,
                drafts.Select(d => new KnowledgeChunkResult(d.Ordinal, d.Text, d.Locator, d.StartOffset, null)).ToArray()), ct);
            var checkedChunks = Check(result, model, drafts.Count);
            chunks = checkedChunks.Select((c, i) => new KnowledgeIndexChunk { DocumentId = job.DocumentId, Ordinal = c.Ordinal, Text = c.Text,
                Locator = c.Locator, StartOffset = c.StartOffset, Embedding = c.Embedding!, Section = drafts[i].Section,
                RequirementCodes = drafts[i].RequirementCodes }).ToArray();
        }
        else
        {
            if (source.ContentType.StartsWith("image/", StringComparison.Ordinal))
                throw new DocumentException(415, "Ảnh không có chữ nên không đưa vào knowledge base.");
            var bytes = await documents.ReadAsync(job.DocumentId, ct);
            result = await pipeline.IndexDocumentAsync(source.FileName, bytes, model, job.ForceOcr, ct);
            chunks = Check(result, model, null).Select(c => new KnowledgeIndexChunk { DocumentId = job.DocumentId, Ordinal = c.Ordinal,
                Text = c.Text, Locator = c.Locator, StartOffset = c.StartOffset, Embedding = c.Embedding! }).ToArray();
        }
        // The source may have been revoked while the model was working.
        var again = (await repository.SourcesAsync([job.DocumentId], ct)).SingleOrDefault();
        if (again is null || again.Disabled || !again.Live) throw new DocumentException(410, "Nguồn đã bị vô hiệu hóa hoặc thu hồi.");
        await repository.CompleteAsync(job, chunks, model, SarResults.Cut(result.PipelineVersion, 100), SarResults.Cut(result.Warning, 500), ct);
    }

    // The AI service output is checked like any external input: model, order, sizes, one dimension, finite numbers.
    public static IReadOnlyList<KnowledgeChunkResult> Check(KnowledgeIndexResult? result, string model, int? expected)
    {
        if (result is null || result.Model != model || result.Chunks is null || result.Chunks.Count is 0 or > KnowledgeCodes.MaxChunks
            || expected is int n && result.Chunks.Count != n || string.IsNullOrWhiteSpace(result.PipelineVersion) || result.PipelineVersion.Length > 100)
            throw new AiServiceException(502, "Kết quả index không khớp model hoặc giới hạn xử lý.");
        var dimension = result.Chunks[0].Embedding?.Length ?? 0;
        if (dimension is <= 0 or > 4096 || result.Chunks.Where((c, i) => c.Ordinal != i + 1 || c.Text is not { Length: > 0 and <= KnowledgeCodes.MaxChunkText }
                || c.Locator is null || c.Locator.Length > 100 || c.StartOffset < 0 || c.Embedding is null || c.Embedding.Length != dimension
                || c.Embedding.Any(v => !float.IsFinite(v))).Any())
            throw new AiServiceException(502, "Chunk hoặc embedding từ AI service không hợp lệ.");
        return result.Chunks;
    }
}
