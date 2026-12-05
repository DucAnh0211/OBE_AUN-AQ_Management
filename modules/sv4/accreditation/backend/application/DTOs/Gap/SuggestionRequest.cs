namespace ObeAunQa.Modules.Accreditation.Application;

// AI contract: what one requirement has and lacks; the model points at fitting evidence already in the store (candidates)
// and proposes documents to add.
public sealed record SuggestionRequest(string RequirementCode, string Statement, string CriterionCode, string CriterionTitle, string Status,
    IReadOnlyList<string> Expectations, IReadOnlyList<string> Claims, IReadOnlyList<SuggestionEvidence> Evidence,
    IReadOnlyList<string>? Checkpoints = null, IReadOnlyList<SuggestionCandidate>? Candidates = null);
