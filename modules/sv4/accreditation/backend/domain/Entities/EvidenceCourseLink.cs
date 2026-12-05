namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// UC22: evidence attached to a course of the programme. ProgramCourseId refers to Curriculum by value only.
public class EvidenceCourseLink
{
    public long EvidenceId { get; set; }

    public long ProgramCourseId { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual Evidence Evidence { get; set; } = null!;
}
