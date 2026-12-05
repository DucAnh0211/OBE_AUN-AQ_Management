namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// One self-assessment report uploaded for one programme accreditation round, with its processing state.
public class SarDocument
{
    public long Id { get; set; }

    public long AccreditationId { get; set; }

    public Guid DocumentId { get; set; }

    public string Status { get; set; } = null!;

    public string? Model { get; set; }

    public string? PromptVersion { get; set; }

    public string? Error { get; set; }

    // Non-fatal notes of the last run, e.g. requirements the SAR has no section for.
    public string? Warning { get; set; }

    public Guid? Lease { get; set; }

    public DateTime? LeaseUntil { get; set; }

    public int Attempts { get; set; }

    public long CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public virtual ProgramAccreditation Accreditation { get; set; } = null!;

    // Where the outline came from: bookmark, heading (styles) or detected (numbering only, least reliable).
    public string? OutlineSource { get; set; }

    public virtual ICollection<SarSection> Sections { get; set; } = new List<SarSection>();

    public virtual ICollection<SarOutlineNode> Nodes { get; set; } = new List<SarOutlineNode>();
}
