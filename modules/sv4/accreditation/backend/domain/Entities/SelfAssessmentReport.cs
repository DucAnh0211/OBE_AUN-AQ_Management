namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// AI-drafted self-assessment report of one accreditation round: one section per AUN-QA criterion of the round's framework.
// Facts are the programme figures frozen when the report was created ("D…" references), so every draft cites the same numbers.
public class SelfAssessmentReport
{
    public long Id { get; set; }

    public long AccreditationId { get; set; }

    // Programme version the figures were read from (Curriculum, by value).
    public long VersionId { get; set; }

    public string Title { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string Facts { get; set; } = "[]";

    public long CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public long? ApprovedBy { get; set; }

    public DateTime? ApprovedAt { get; set; }

    // The approved report saved into the evidence store (a DOCX document), if a person did so.
    public long? EvidenceId { get; set; }

    public virtual ICollection<SelfAssessmentSection> Sections { get; set; } = new List<SelfAssessmentSection>();
}
