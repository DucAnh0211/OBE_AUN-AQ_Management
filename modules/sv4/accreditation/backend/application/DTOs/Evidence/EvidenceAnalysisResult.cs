namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record EvidenceAnalysisResult(
    string Model,
    string PromptVersion,
    string Summary,
    string DocType,
    IReadOnlyList<EvidenceRequirementSuggestion> Requirements,
    bool Truncated,
    int Characters,
    int Dropped,
    string? Warning,
    AiUsage? Usage = null);
