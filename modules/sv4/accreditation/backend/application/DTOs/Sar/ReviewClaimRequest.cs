namespace ObeAunQa.Modules.Accreditation.Application;

// accepted | rejected | proposed (undo a review).
public sealed record ReviewClaimRequest(string? Status);
