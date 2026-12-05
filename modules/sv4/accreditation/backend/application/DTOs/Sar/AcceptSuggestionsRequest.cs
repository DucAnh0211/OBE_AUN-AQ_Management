namespace ObeAunQa.Modules.Accreditation.Application;

// Accept the suggestion of every node not reviewed yet whose confidence is at least MinConfidence (default: high only).
public sealed record AcceptSuggestionsRequest(double? MinConfidence);
