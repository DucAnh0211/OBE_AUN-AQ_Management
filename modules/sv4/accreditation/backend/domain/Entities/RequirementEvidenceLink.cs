namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// Edge layer 1 → layer 3 that does not pass through the SAR, so gaps the SAR is silent about stay visible.
public class RequirementEvidenceLink
{
    public long RequirementId { get; set; }

    public long EvidenceId { get; set; }

    public string Source { get; set; } = null!;

    public bool Confirmed { get; set; }

    public long? ConfirmedBy { get; set; }

    // Why a machine-made edge was proposed (the AI's reason, with the quote it found in the document).
    public string? Reason { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual Evidence Evidence { get; set; } = null!;
}
