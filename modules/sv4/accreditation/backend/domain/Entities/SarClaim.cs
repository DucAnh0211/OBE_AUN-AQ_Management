namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// Layer 2: one assertion the school makes in its SAR. Never evidence by itself.
public class SarClaim
{
    public long Id { get; set; }

    public long SarId { get; set; }

    public long SectionId { get; set; }

    public int Ordinal { get; set; }

    public string Text { get; set; } = null!;

    // Verbatim sentence of the SAR the claim was taken from; the AI service rejects claims without one.
    public string Quote { get; set; } = "";

    // Evidence codes the SAR cites for this claim, e.g. "H4.04.02.01".
    public string[] CitedCodes { get; set; } = [];

    // LMS data topics the claim talks about (EvidenceCodes.LmsSources).
    public string[] LmsTopics { get; set; } = [];

    public string Status { get; set; } = null!;

    public string? Model { get; set; }

    public long? ReviewedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public virtual SarSection Section { get; set; } = null!;

    public virtual ICollection<RequirementClaimLink> RequirementLinks { get; set; } = new List<RequirementClaimLink>();

    public virtual ICollection<ClaimEvidenceLink> EvidenceLinks { get; set; } = new List<ClaimEvidenceLink>();
}
