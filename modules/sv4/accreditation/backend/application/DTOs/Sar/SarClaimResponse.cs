namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarClaimResponse(
    long Id,
    long SectionId,
    int Ordinal,
    string Text,
    string Quote,
    IReadOnlyList<string> RequirementCodes,
    IReadOnlyList<string> CitedCodes,
    IReadOnlyList<string> LmsTopics,
    string Status,
    string? Model,
    long? ReviewedBy,
    IReadOnlyList<SarClaimEvidenceInfo> Evidence);
