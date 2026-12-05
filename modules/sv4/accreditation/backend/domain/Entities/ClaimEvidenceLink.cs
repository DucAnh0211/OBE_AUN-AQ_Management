namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// Edge layer 2 → layer 3. Machine-made edges stay unconfirmed until a reviewer confirms them.
public class ClaimEvidenceLink
{
    public long ClaimId { get; set; }

    public long EvidenceId { get; set; }

    public string Relation { get; set; } = null!;

    public string Source { get; set; } = null!;

    public bool Confirmed { get; set; }

    public long? ConfirmedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual SarClaim Claim { get; set; } = null!;

    public virtual Evidence Evidence { get; set; } = null!;
}
