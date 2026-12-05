namespace ObeAunQa.Modules.Accreditation.Application;

// AI contract: one SAR section plus the requirements its claims may be linked to.
public sealed record SarClaimsRequest(string CriterionCode, string? RequirementCode, string Heading, string Text,
    IReadOnlyList<SarRequirementInput> Requirements);
