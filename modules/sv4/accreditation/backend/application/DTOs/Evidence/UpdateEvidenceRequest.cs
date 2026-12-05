namespace ObeAunQa.Modules.Accreditation.Application;

// DocType is one of EvidenceCodes.DocTypes, or null/empty for none.
public sealed record UpdateEvidenceRequest(string? Title, string? Code, string? Summary, string? DocType = null);
