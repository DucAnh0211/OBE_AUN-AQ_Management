namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// One successful LLM-backed call of the SV4 AI service: tokens, time and model, for cost measurement and audit.
public class AiUsageRecord
{
    public long Id { get; set; }

    public long AccreditationId { get; set; }

    public long? SarId { get; set; }

    public long? EvidenceId { get; set; }

    public long? RequirementId { get; set; }

    public string Operation { get; set; } = null!;

    public string Model { get; set; } = null!;

    public string PromptVersion { get; set; } = null!;

    public int InputTokens { get; set; }

    public int OutputTokens { get; set; }

    public int Calls { get; set; }

    public int DurationMs { get; set; }

    public long CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }
}
