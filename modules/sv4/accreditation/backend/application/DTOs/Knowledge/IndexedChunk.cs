namespace ObeAunQa.Modules.Accreditation.Application;

// One chunk with its embedding. Section is "Tiêu chí x.y" (or "Tiêu chuẩn x") for a SAR, null otherwise.
public sealed record IndexedChunk(
    Guid DocumentId,
    int Ordinal,
    string Text,
    string Locator,
    int StartOffset,
    float[] Embedding,
    string? Section,
    IReadOnlyList<string> RequirementCodes);
