namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// A slice of the SAR under one criterion (and, when the heading names it, one requirement).
public class SarSection
{
    public long Id { get; set; }

    public long SarId { get; set; }

    public long CriterionId { get; set; }

    public long? RequirementId { get; set; }

    public string Heading { get; set; } = null!;

    public string Text { get; set; } = null!;

    public string LocatorStart { get; set; } = null!;

    public string? LocatorEnd { get; set; }

    public int Ordinal { get; set; }

    // Images and tables cut out of the section (they are blocks of their own, not text).
    public int FigureCount { get; set; }

    public int TableCount { get; set; }

    // AI claim extraction of this section, run when a person asks for it; null until then.
    public string? ClaimsStatus { get; set; }

    public string? ClaimsError { get; set; }

    public virtual ICollection<SarBlock> Blocks { get; set; } = new List<SarBlock>();

    public virtual SarDocument Sar { get; set; } = null!;

    public virtual ICollection<SarClaim> Claims { get; set; } = new List<SarClaim>();
}
