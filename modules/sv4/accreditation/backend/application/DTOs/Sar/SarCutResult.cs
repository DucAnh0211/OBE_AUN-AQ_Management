namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarCutResult(IReadOnlyList<SarSectionResult> Sections, string? Warning);
