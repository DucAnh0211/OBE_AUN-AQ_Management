namespace ObeAunQa.Modules.Accreditation.Application;

// Read model of a layer-3 record for the gap analysis: kind, status and its direct requirement edges.
public sealed record GapEvidence(long Id, string Kind, string Status, string? LmsSource, IReadOnlyList<GapLink> Requirements);
