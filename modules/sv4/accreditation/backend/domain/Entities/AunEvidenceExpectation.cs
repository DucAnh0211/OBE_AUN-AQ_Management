namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// Layer 1 metadata: a source of evidence that the AUN-QA guide expects for a criterion.
// System-wide like the framework itself; LmsSource is set when the academic module can generate it.
public class AunEvidenceExpectation
{
    public long Id { get; set; }

    public long CriterionId { get; set; }

    public string Title { get; set; } = null!;

    public string Kind { get; set; } = null!;

    public string? LmsSource { get; set; }

    public int? SourcePage { get; set; }

    public int DisplayOrder { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual AunCriterion Criterion { get; set; } = null!;
}
