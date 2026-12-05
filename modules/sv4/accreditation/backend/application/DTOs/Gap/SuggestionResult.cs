namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SuggestionResult(string Model, string PromptVersion, IReadOnlyList<EvidenceSuggestion> Suggestions,
    IReadOnlyList<EvidenceMatch>? Matches = null, AiUsage? Usage = null);
