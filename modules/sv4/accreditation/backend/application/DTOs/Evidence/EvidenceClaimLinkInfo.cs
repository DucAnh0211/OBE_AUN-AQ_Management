namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record EvidenceClaimLinkInfo(long ClaimId, string Relation, string Source, bool Confirmed, long? ConfirmedBy);
