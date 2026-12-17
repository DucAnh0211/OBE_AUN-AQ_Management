namespace ObeAunQa.Modules.Curriculum.Application;

/// <summary>A course offering a student may register for, as the student sees it.</summary>
public sealed record RegistrationOffering(CourseOfferingInfo Offering, string ProgramName, bool Registered, bool Full);

/// <summary>One course offering the signed-in student registered for. Results appear only once grades are published.</summary>
public sealed record MyCourseOffering(CourseOfferingInfo Offering, long EnrollmentId, string AttemptKind, bool CanCancel, bool Published,
    decimal? FinalScore, string? LetterGrade, decimal? GradePoint, bool? Passed, string? SpecialMark);

/// <summary>A CLO of the course and the PLOs it contributes to.</summary>
public sealed record StudentCloInfo(string Code, string Statement, IReadOnlyList<string> Plos);

/// <summary>Course details a registered student follows: assessment scheme, CLOs and, once published, component scores.</summary>
public sealed record MyCourseOfferingDetail(MyCourseOffering Summary, AssessmentScheme Scheme, IReadOnlyList<StudentCloInfo> Clos,
    IReadOnlyDictionary<string, decimal?>? Scores);
