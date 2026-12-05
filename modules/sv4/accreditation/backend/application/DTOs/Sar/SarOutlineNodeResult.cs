namespace ObeAunQa.Modules.Accreditation.Application;

// One node of the outline the AI service read (bookmark, heading style or detected heading).
public sealed record SarOutlineNodeResult(int Ordinal, int Level, string Title, int Page, double? Top, string Locator, SarOutlineSuggestion Suggestion);
