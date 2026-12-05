namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// One entry of the SAR's own outline (bookmark, heading style or detected heading), with the AUN-QA place the
// system suggests for it and the place a person confirmed. Content is cut only from confirmed nodes.
public class SarOutlineNode
{
    public long Id { get; set; }

    public long SarId { get; set; }

    public int Ordinal { get; set; }

    public int Level { get; set; }

    public string Title { get; set; } = null!;

    public string Locator { get; set; } = null!;

    // PDF page (1-based) and distance from the page top in points; page 0 and a block index for DOCX/TXT/MD.
    public int Page { get; set; }

    public double? Top { get; set; }

    public string SuggestedKind { get; set; } = null!;

    public long? SuggestedCriterionId { get; set; }

    public long? SuggestedRequirementId { get; set; }

    public double Confidence { get; set; }

    public string? SuggestionReason { get; set; }

    // Null until reviewed.
    public string? Kind { get; set; }

    public long? CriterionId { get; set; }

    public long? RequirementId { get; set; }

    public long? ReviewedBy { get; set; }

    public DateTime? ReviewedAt { get; set; }

    public virtual SarDocument Sar { get; set; } = null!;
}
