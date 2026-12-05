namespace ObeAunQa.Modules.Accreditation.Application;

// A verbatim quote of the SAR, with the block (and page) it was found in so the reader can open it there.
public sealed record RubricQuote(string Text, long? BlockId, string? Locator);
