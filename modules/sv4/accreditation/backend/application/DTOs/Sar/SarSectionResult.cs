namespace ObeAunQa.Modules.Accreditation.Application;

// One section of the cut SAR: a requirement (or a criterion introduction) and its blocks.
public sealed record SarSectionResult(string CriterionCode, string? RequirementCode, string Heading, string Text,
    string LocatorStart, string? LocatorEnd, int Ordinal, int FigureCount, int TableCount, IReadOnlyList<SarBlockResult> Blocks);
