namespace ObeAunQa.Modules.Accreditation.Application;

// AI contract: chunks with embeddings of one document (or of the SAR chunks .NET sent).
public sealed record KnowledgeIndexResult(string Model, string PipelineVersion, IReadOnlyList<KnowledgeChunkResult> Chunks, string? Warning,
    AiUsage? Usage = null);
