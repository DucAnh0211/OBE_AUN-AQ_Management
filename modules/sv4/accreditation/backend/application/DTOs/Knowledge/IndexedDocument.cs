namespace ObeAunQa.Modules.Accreditation.Application;

// Public knowledge base contract (SV4 → SV5): a document whose index is ready and that the caller may still cite.
public sealed record IndexedDocument(
    Guid DocumentId,
    string Title,
    string FileName,
    string SourceKind,
    string EmbeddingModel,
    int Dimensions,
    int ChunkCount,
    string PipelineVersion,
    SourceLabel Label);
