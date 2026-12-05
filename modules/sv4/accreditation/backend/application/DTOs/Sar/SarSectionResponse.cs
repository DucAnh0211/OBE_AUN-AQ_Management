namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarSectionResponse(
    long Id,
    string CriterionCode,
    long? RequirementId,
    string? RequirementCode,
    string Heading,
    string Preview,
    int TextLength,
    string LocatorStart,
    string? LocatorEnd,
    int Ordinal,
    int ClaimCount,
    int FigureCount,
    int TableCount,
    string? ClaimsStatus,
    string? ClaimsError,
    IReadOnlyList<SarBlockResponse>? Blocks = null,
    string? Text = null);
