namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarRubricFindingResult(string Code, string Status, string Rationale, IReadOnlyList<string> Quotes);
