namespace ObeAunQa.Modules.Curriculum.Application;

public sealed record CreateCourseOffering(long ProgramCourseId, string AcademicPeriod, string? GroupName = null, int? Capacity = null,
    IReadOnlyList<OfferingLecturerInput>? Lecturers = null);
