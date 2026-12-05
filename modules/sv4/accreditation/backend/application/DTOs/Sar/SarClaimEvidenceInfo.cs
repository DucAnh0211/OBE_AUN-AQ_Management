namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarClaimEvidenceInfo(long EvidenceId, string Kind, string? Code, string Title, string Status,
    string Relation, string Source, bool Confirmed);
