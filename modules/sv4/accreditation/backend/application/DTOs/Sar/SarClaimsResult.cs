namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarClaimsResult(string Model, string PromptVersion, IReadOnlyList<SarClaimResult> Claims, AiUsage? Usage = null);
