namespace ObeAunQa.Modules.Accreditation.Application;

// Evidence already in the store but not linked to the requirement, offered to the AI as a possible match.
public sealed record SuggestionCandidate(long Id, string Title, string Kind, string? DocType, string? Summary);
