namespace ObeAunQa.Modules.Accreditation.Application;

// What SV4 knows about a source document for the index: its kind, whether it may be cited, and its label parts.
// Live is false for a disabled source, an evidence no longer active, or a SAR whose cut is gone.
public sealed record KnowledgeSource(
    Guid DocumentId,
    string Title,
    string FileName,
    string ContentType,
    bool Disabled,
    string SourceKind,
    bool Live,
    long? AccreditationId,
    long? ProgramId,
    string? EvidenceCode,
    string? EvidenceTitle,
    IReadOnlyList<string> RequirementCodes,
    string? SarTitle);
