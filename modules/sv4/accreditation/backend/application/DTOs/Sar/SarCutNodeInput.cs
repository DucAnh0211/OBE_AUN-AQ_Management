namespace ObeAunQa.Modules.Accreditation.Application;

// A confirmed outline node, sent back to the AI service to cut the content at its position.
public sealed record SarCutNodeInput(int Ordinal, string Kind, string? CriterionCode, string? RequirementCode, string Title, int Page, double? Top);
