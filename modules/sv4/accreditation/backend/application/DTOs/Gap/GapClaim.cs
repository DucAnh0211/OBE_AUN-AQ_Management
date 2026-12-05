namespace ObeAunQa.Modules.Accreditation.Application;

// Read model of a SAR claim for the gap analysis: its requirements and its evidence edges.
public sealed record GapClaim(long Id, string Status, IReadOnlyList<long> RequirementIds, IReadOnlyList<GapLink> Evidence);
