namespace ObeAunQa.Modules.Accreditation.Application;

// A block of cut content: text, a table (rows of cells) or an image (base64), in reading order.
public sealed record SarBlockResult(string Kind, string? Text, IReadOnlyList<IReadOnlyList<string>>? Rows, string? Image, string? ContentType,
    string? Label, string Locator);
