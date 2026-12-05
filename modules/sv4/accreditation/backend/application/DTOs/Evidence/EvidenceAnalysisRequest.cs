namespace ObeAunQa.Modules.Accreditation.Application;

// AI contract: the title of a document and the requirements it may be linked to (sent with the file).
public sealed record EvidenceAnalysisRequest(string Title, IReadOnlyList<SarRequirementInput> Requirements);
