namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarCheckpointFindingResponse(
    long Id,
    long CheckpointId,
    string Code,
    int Ordinal,
    string Text,
    string AiStatus,
    string AiRationale,
    IReadOnlyList<RubricQuote> Quotes,
    string? ReviewerStatus,
    string? ReviewerNote,
    long? ReviewedBy,
    DateTime? ReviewedAt,
    string EffectiveStatus);
