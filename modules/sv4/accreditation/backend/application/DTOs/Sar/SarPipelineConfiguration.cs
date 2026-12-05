namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarPipelineConfiguration(bool ClaimsConfigured, string? Model, string? PromptVersion, string? Error,
    string? RubricPromptVersion = null, string? EvidencePromptVersion = null, string? SuggestionsPromptVersion = null,
    bool EmbeddingConfigured = false, string? EmbeddingModel = null);
