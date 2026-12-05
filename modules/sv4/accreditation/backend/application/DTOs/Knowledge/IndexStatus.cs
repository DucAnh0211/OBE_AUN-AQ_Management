namespace ObeAunQa.Modules.Accreditation.Application;

// Index state of one document; Status is uploaded, queued, processing, ready, failed or disabled.
public sealed record IndexStatus(
    Guid DocumentId,
    string SourceKind,
    string Status,
    int ChunkCount,
    int Dimensions,
    string? Model,
    string? PipelineVersion,
    string? Error,
    string? Warning);
