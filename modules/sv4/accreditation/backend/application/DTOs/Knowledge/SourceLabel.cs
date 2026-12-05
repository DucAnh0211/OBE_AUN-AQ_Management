namespace ObeAunQa.Modules.Accreditation.Application;

// What a citation shows next to the quote, built by SV4 from the accreditation dossier. RequirementCodes of an evidence
// document are its reviewer-confirmed links only; a SAR chunk carries its own requirement in IndexedChunk.Section.
public sealed record SourceLabel(
    string Display,
    string? EvidenceCode,
    IReadOnlyList<string> RequirementCodes,
    long? AccreditationId,
    long? ProgramId,
    string? ProgramCode);
