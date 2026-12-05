using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.Modules.Curriculum.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Application;

// The two public contracts of the knowledge base index for SV5: reading it (search) and running it (knowledge base page).
// Access is the caller's: the DbContext filters school and audience, and an evidence or a SAR also needs the programme of
// its accreditation round (lecturers see the dossiers of the programmes they may read; students never see them).
public sealed class KnowledgeIndexService(
    IKnowledgeIndexRepository repository,
    KnowledgeIndexer indexer,
    IAccessControlService access,
    CurriculumService curriculum,
    ICurrentUser user) : IKnowledgeIndex, IKnowledgeIngestion
{
    private const int PageSize = 20;

    // --- IKnowledgeIndex (SV5 search)

    public async Task<IReadOnlyList<IndexedDocument>> DocumentsAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct)
    {
        var (sources, jobs) = await CitableSourcesAsync(documentIds, ct);
        var programs = new Dictionary<long, string?>();
        var result = new List<IndexedDocument>();
        foreach (var source in sources)
        {
            var job = jobs[source.DocumentId];
            result.Add(new IndexedDocument(source.DocumentId, source.Title, source.FileName, source.SourceKind, job.Model ?? "", job.Dimensions,
                job.ChunkCount, job.PipelineVersion ?? "", await LabelAsync(source, programs, ct)));
        }
        return result;
    }

    public async Task<IReadOnlyList<IndexedChunk>> ChunkBatchAsync(IReadOnlyCollection<Guid> documentIds, int offset, CancellationToken ct)
    {
        var (sources, _) = await CitableSourcesAsync(documentIds, ct);
        if (sources.Count == 0) return [];
        var byId = sources.ToDictionary(s => s.DocumentId);
        var chunks = await repository.ChunkBatchAsync(byId.Keys, Math.Max(0, offset), KnowledgeCodes.BatchSize, true, ct);
        return chunks.Select(c => Chunk(c, byId[c.DocumentId])).ToArray();
    }

    public async Task<IndexedChunk?> FindChunkAsync(Guid documentId, int ordinal, CancellationToken ct)
    {
        var (sources, _) = await CitableSourcesAsync([documentId], ct);
        if (sources.Count == 0) return null;
        var chunk = await repository.FindChunkAsync(documentId, ordinal, ct);
        return chunk is null ? null : Chunk(chunk, sources[0]);
    }

    public async Task<IReadOnlyList<IndexedChunk>> SectionAsync(Guid documentId, string locator, CancellationToken ct)
    {
        var (sources, _) = await CitableSourcesAsync([documentId], ct);
        if (sources.Count == 0) return [];
        return (await repository.SectionAsync(documentId, locator, ct)).Select(c => Chunk(c, sources[0])).ToArray();
    }

    public async Task<IReadOnlySet<Guid>> CitableAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct) =>
        (await CitableSourcesAsync(documentIds, ct)).Sources.Select(s => s.DocumentId).ToHashSet();

    // --- IKnowledgeIngestion (SV5 knowledge base page)

    public async Task<IndexStatus?> StatusAsync(Guid documentId, CancellationToken ct) => (await StatusesAsync([documentId], ct)).SingleOrDefault();

    public async Task<IReadOnlyList<IndexStatus>> StatusesAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct)
    {
        var visible = (await repository.SourcesAsync(Distinct(documentIds), ct)).Select(s => s.DocumentId).ToHashSet();
        return (await repository.JobsAsync(visible, ct)).Select(j => new IndexStatus(j.DocumentId, j.SourceKind, j.Status, j.ChunkCount,
            j.Dimensions, j.Model, j.PipelineVersion, j.Error, j.Warning)).ToArray();
    }

    public async Task QueueAsync(Guid documentId, bool forceOcr, CancellationToken ct)
    {
        var source = await WritableSourceAsync(documentId, ct);
        if (source.ContentType.StartsWith("image/", StringComparison.Ordinal))
            throw new DocumentException(415, "Ảnh không có chữ nên không đưa vào knowledge base.");
        if (source.SourceKind == KnowledgeCodes.Kinds.Sar && !source.Live)
            throw new DocumentException(409, "SAR chưa được cắt theo mục lục, chưa index được.");
        if (source.SourceKind == KnowledgeCodes.Kinds.Evidence && !source.Live)
            throw new DocumentException(410, "Minh chứng đã bị vô hiệu hóa.");
        await indexer.EnqueueAsync(documentId, source.SourceKind, ct, forceOcr);
    }

    public async Task RevokeAsync(Guid documentId, CancellationToken ct)
    {
        _ = await WritableSourceAsync(documentId, ct, allowDisabled: true);
        await indexer.RevokeAsync(documentId, ct);
    }

    public async Task<IReadOnlyList<IndexedChunk>> ChunksAsync(Guid documentId, int page, CancellationToken ct)
    {
        var source = (await repository.SourcesAsync([documentId], ct)).SingleOrDefault() ?? throw new DocumentException(404, "Không tìm thấy tài liệu.");
        var job = (await repository.JobsAsync([documentId], ct)).SingleOrDefault();
        if (job?.Status != KnowledgeCodes.Statuses.Ready) return [];
        var chunks = await repository.ChunkBatchAsync([documentId], (Math.Clamp(page, 1, 100) - 1) * PageSize, PageSize, false, ct);
        return chunks.Select(c => Chunk(c, source)).ToArray();
    }

    // --- Rules

    // Ready in the index, still live, and readable by the caller (programme of an evidence or a SAR included).
    private async Task<(IReadOnlyList<KnowledgeSource> Sources, IReadOnlyDictionary<Guid, KnowledgeJob> Jobs)> CitableSourcesAsync(
        IReadOnlyCollection<Guid> documentIds, CancellationToken ct)
    {
        var ids = Distinct(documentIds);
        if (ids.Length == 0) return ([], new Dictionary<Guid, KnowledgeJob>());
        var jobs = (await repository.JobsAsync(ids, ct)).Where(j => j.Status == KnowledgeCodes.Statuses.Ready).ToDictionary(j => j.DocumentId);
        var readable = new Dictionary<long, bool>();
        var sources = new List<KnowledgeSource>();
        foreach (var source in await repository.SourcesAsync(jobs.Keys, ct))
        {
            if (source.Disabled || !source.Live) continue;
            if (source.SourceKind != KnowledgeCodes.Kinds.Document)
            {
                if (user.Role == SystemRoles.Student || source.ProgramId is not long program) continue;
                if (!readable.TryGetValue(program, out var ok)) readable[program] = ok = await access.CanReadProgramAsync(program, ct);
                if (!ok) continue;
            }
            sources.Add(source);
        }
        return (sources, jobs);
    }

    private async Task<KnowledgeSource> WritableSourceAsync(Guid documentId, CancellationToken ct, bool allowDisabled = false)
    {
        if (!SystemRoles.IsAdmin(user.Role)) throw new AccreditationForbiddenException("Chỉ admin được quản lý knowledge base.");
        var source = (await repository.SourcesAsync([documentId], ct)).SingleOrDefault() ?? throw new DocumentException(404, "Không tìm thấy tài liệu.");
        if (source.Disabled && !allowDisabled) throw new DocumentException(410, "Tài liệu đã bị vô hiệu hóa.");
        return source;
    }

    private async Task<SourceLabel> LabelAsync(KnowledgeSource s, Dictionary<long, string?> programs, CancellationToken ct)
    {
        string? programCode = null;
        if (s.ProgramId is long id && !programs.TryGetValue(id, out programCode))
        {
            try { programCode = (await curriculum.GetProgramAsync(id, ct)).Code; } catch (Exception) { programCode = null; }
            programs[id] = programCode;
        }
        return new SourceLabel(Display(s), s.EvidenceCode, s.RequirementCodes, s.AccreditationId, s.ProgramId, programCode);
    }

    public static string Display(KnowledgeSource s) => s.SourceKind switch
    {
        KnowledgeCodes.Kinds.Evidence => s.EvidenceCode is { } code ? $"Minh chứng {code} · {s.EvidenceTitle ?? s.Title}" : $"Minh chứng · {s.EvidenceTitle ?? s.Title}",
        KnowledgeCodes.Kinds.Sar => $"SAR · {s.SarTitle ?? s.Title}",
        _ => s.Title,
    };

    // An evidence chunk takes the requirements its document is confirmed for; a SAR chunk keeps the one of its section.
    private static IndexedChunk Chunk(KnowledgeIndexChunk c, KnowledgeSource s) => new(c.DocumentId, c.Ordinal, c.Text, c.Locator, c.StartOffset,
        c.Embedding, c.Section, s.SourceKind == KnowledgeCodes.Kinds.Evidence ? s.RequirementCodes : c.RequirementCodes);

    private static Guid[] Distinct(IReadOnlyCollection<Guid> ids) => ids.Distinct().Take(500).ToArray();
}
