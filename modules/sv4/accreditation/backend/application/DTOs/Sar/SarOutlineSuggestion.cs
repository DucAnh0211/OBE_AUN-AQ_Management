namespace ObeAunQa.Modules.Accreditation.Application;

// Where the AI service suggests an outline node belongs: requirement, criterion, merge or none, with its confidence (0–1).
public sealed record SarOutlineSuggestion(string Kind, string? CriterionCode, string? RequirementCode, double Confidence, string? Reason);
