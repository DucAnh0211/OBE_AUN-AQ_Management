namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// Layer 1 rubric: one checkpoint of a requirement for the AI SAR check, split from the official statement (TextEn quotes
// the part it covers) with Diagnostic Questions of the guide. System-wide like the framework; the split is the project's.
public class AunRequirementCheckpoint
{
    public long Id { get; set; }

    public long RequirementId { get; set; }

    public string Code { get; set; } = null!;

    public int Ordinal { get; set; }

    public string Text { get; set; } = null!;

    public string TextEn { get; set; } = null!;

    public string[] Questions { get; set; } = [];

    public int? QuestionPage { get; set; }

    public string RubricVersion { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public virtual AunRequirement Requirement { get; set; } = null!;
}
