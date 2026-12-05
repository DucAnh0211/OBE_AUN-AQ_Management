namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record EvidenceRequirementLinkInfo(long RequirementId, string RequirementCode, string Source, bool Confirmed, long? ConfirmedBy,
    string? Reason = null);
