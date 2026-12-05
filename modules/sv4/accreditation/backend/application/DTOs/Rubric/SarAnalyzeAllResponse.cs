namespace ObeAunQa.Modules.Accreditation.Application;

// Analyse-all: sections queued for the AI, and requirements without a SAR part (recorded as missing at once, no LLM).
public sealed record SarAnalyzeAllResponse(int QueuedSections, int NoSectionRequirements, SarDocumentResponse Sar);
