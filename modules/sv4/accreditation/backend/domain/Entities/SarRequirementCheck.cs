namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// AI SAR check of one requirement in one SAR, against its rubric. InputSha256 covers everything the verdict depends on
// (section text, checkpoints, rubric, model, prompt), so an unchanged input is never sent to the model twice.
public class SarRequirementCheck
{
    public long Id { get; set; }

    public long SarId { get; set; }

    public long RequirementId { get; set; }

    public long? SectionId { get; set; }

    public string Status { get; set; } = null!;

    public string? Model { get; set; }

    public string? PromptVersion { get; set; }

    public string? RubricVersion { get; set; }

    public string? InputSha256 { get; set; }

    // Quotes the model gave that are not in the SAR text (dropped before storing): the hallucination count of the run.
    public int DroppedQuotes { get; set; }

    public string? Error { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public virtual ICollection<SarCheckpointFinding> Findings { get; set; } = new List<SarCheckpointFinding>();
}
