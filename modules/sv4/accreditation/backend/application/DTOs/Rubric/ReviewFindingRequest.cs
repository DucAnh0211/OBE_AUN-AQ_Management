namespace ObeAunQa.Modules.Accreditation.Application;

// A reviewer's verdict on one checkpoint (addressed, partial, missing), or null to fall back to the AI's.
public sealed record ReviewFindingRequest(string? Status, string? Note);
