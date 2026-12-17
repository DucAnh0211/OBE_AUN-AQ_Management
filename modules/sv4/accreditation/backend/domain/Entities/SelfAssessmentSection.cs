namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// One criterion of a self-assessment report. Content is the current text (AI draft, then a person's edits) as JSON statements,
// each with the references it rests on; Sources keeps the title of every reference so the report reads the same later.
public class SelfAssessmentSection
{
    public long Id { get; set; }

    public long ReportId { get; set; }

    public long CriterionId { get; set; }

    public int DisplayOrder { get; set; }

    public string Status { get; set; } = null!;

    public string? Content { get; set; }

    public string Sources { get; set; } = "[]";

    public int? SuggestedRating { get; set; }

    public int? Rating { get; set; }

    public string? RatingRationale { get; set; }

    public string? Model { get; set; }

    public string? PromptVersion { get; set; }

    // References the model gave that were not offered (dropped before storing).
    public int DroppedRefs { get; set; }

    public string? Error { get; set; }

    public DateTime? GeneratedAt { get; set; }

    public long? UpdatedBy { get; set; }

    public DateTime UpdatedAt { get; set; }

    public long? ApprovedBy { get; set; }

    public DateTime? ApprovedAt { get; set; }

    // Optimistic concurrency: every change increments it; an edit must name the revision it was made on.
    public int Revision { get; set; }

    public virtual SelfAssessmentReport Report { get; set; } = null!;
}
