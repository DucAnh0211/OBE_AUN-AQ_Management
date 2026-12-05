namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// One checkpoint of a SAR check. The AI verdict and the reviewer's verdict are kept apart: a new AI run replaces the AI
// columns only, so what a person decided stays and can be compared with what the model said.
public class SarCheckpointFinding
{
    public long Id { get; set; }

    public long CheckId { get; set; }

    public long CheckpointId { get; set; }

    public string AiStatus { get; set; } = null!;

    public string AiRationale { get; set; } = null!;

    // JSON array of {text, blockId, locator}: verbatim quotes of the SAR, located in its blocks where found.
    public string Quotes { get; set; } = "[]";

    public string? ReviewerStatus { get; set; }

    public string? ReviewerNote { get; set; }

    public long? ReviewedBy { get; set; }

    public DateTime? ReviewedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public virtual SarRequirementCheck Check { get; set; } = null!;
}
