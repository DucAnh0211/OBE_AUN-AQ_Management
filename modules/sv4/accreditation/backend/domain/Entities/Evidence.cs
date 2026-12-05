namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// Layer 3: one piece of evidence of one accreditation round. Kind decides which columns are used:
// document → DocumentId; lms_data → LmsSource/SourceRef/Payload/Sha256/CapturedAt; sar_excerpt → ExcerptText/Locator/OriginClaimId.
public class Evidence
{
    public long Id { get; set; }

    public long AccreditationId { get; set; }

    public string? Code { get; set; }

    public string Title { get; set; } = null!;

    public string Kind { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string? Summary { get; set; }

    public Guid? DocumentId { get; set; }

    public string? LmsSource { get; set; }

    public string? SourceRef { get; set; }

    public string? Payload { get; set; }

    public string? Sha256 { get; set; }

    public DateTime? CapturedAt { get; set; }

    public long? OriginClaimId { get; set; }

    public string? ExcerptText { get; set; }

    public string? Locator { get; set; }

    public long? SupersededById { get; set; }

    // Document type chosen by a person (EvidenceCodes.DocTypes); the AI's proposal stays in AiDocType.
    public string? DocType { get; set; }

    // AI Evidence Assistant on a document: summary and type proposed by the model, kept apart from what a person wrote.
    public string? AiStatus { get; set; }

    public string? AiSummary { get; set; }

    public string? AiDocType { get; set; }

    public string? AiError { get; set; }

    public string? AiModel { get; set; }

    public string? AiPromptVersion { get; set; }

    public DateTime? AiAnalyzedAt { get; set; }

    public long CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public virtual ICollection<ClaimEvidenceLink> ClaimLinks { get; set; } = new List<ClaimEvidenceLink>();

    public virtual ICollection<RequirementEvidenceLink> RequirementLinks { get; set; } = new List<RequirementEvidenceLink>();

    public virtual ICollection<EvidenceCourseLink> CourseLinks { get; set; } = new List<EvidenceCourseLink>();
}
