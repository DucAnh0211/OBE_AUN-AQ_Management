namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarRequirementCheckResponse(
    long Id,
    long RequirementId,
    string RequirementCode,
    long? SectionId,
    string Status,
    string? Model,
    string? PromptVersion,
    string? RubricVersion,
    int DroppedQuotes,
    string? Error,
    DateTime UpdatedAt,
    GapRubricSummary Counts,
    IReadOnlyList<SarCheckpointFindingResponse> Findings);
