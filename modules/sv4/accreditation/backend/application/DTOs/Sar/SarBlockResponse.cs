namespace ObeAunQa.Modules.Accreditation.Application;

// A block of a section; an image is served separately (GET .../blocks/{id}/image).
public sealed record SarBlockResponse(long Id, int Ordinal, string Kind, string? Text, IReadOnlyList<IReadOnlyList<string>>? Rows,
    string? ContentType, string? Label, string Locator);
