namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// Edge layer 1 → layer 2: the AUN requirement a SAR claim speaks to.
public class RequirementClaimLink
{
    public long RequirementId { get; set; }

    public long ClaimId { get; set; }

    public string Source { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public virtual SarClaim Claim { get; set; } = null!;
}
