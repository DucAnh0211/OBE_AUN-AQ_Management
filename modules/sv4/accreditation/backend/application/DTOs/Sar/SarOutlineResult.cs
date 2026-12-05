namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarOutlineResult(string Source, IReadOnlyList<SarOutlineNodeResult> Nodes, string? Warning);
