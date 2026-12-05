namespace ObeAunQa.Modules.Accreditation.Application;

// One requirement of the export used for review and evaluation; SectionText lets a script re-check every quote.
public sealed record SarCheckExportRequirement(
    long RequirementId,
    string RequirementCode,
    string Statement,
    string? Status,
    string? Model,
    string? PromptVersion,
    string? RubricVersion,
    int DroppedQuotes,
    string? SectionText,
    IReadOnlyList<SarCheckpointFindingResponse> Findings);
