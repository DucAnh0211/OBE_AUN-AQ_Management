namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarOutlineNodeResponse(
    long Id,
    int Ordinal,
    int Level,
    string Title,
    string Locator,
    string SuggestedKind,
    long? SuggestedCriterionId,
    long? SuggestedRequirementId,
    string? SuggestedCode,
    double Confidence,
    string? SuggestionReason,
    string? Kind,
    long? CriterionId,
    long? RequirementId,
    string? Code,
    long? ReviewedBy,
    DateTime? ReviewedAt);
