namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarClaimResult(string Text, string Quote, IReadOnlyList<string> RequirementCodes,
    IReadOnlyList<string> CitedCodes, IReadOnlyList<string> LmsTopics);
