namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarDocumentResponse(
    long Id,
    long AccreditationId,
    Guid DocumentId,
    string Title,
    string FileName,
    string Status,
    string? Model,
    string? PromptVersion,
    string? Error,
    string? Warning,
    int Attempts,
    string? OutlineSource,
    int NodeCount,
    int UnreviewedNodeCount,
    int SectionCount,
    int ClaimCount,
    int ProposedClaimCount,
    long CreatedBy,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? KnowledgeStatus = null);
