namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarRubricResult(string Model, string PromptVersion, IReadOnlyList<SarRubricFindingResult> Findings, int Dropped,
    AiUsage? Usage = null);
