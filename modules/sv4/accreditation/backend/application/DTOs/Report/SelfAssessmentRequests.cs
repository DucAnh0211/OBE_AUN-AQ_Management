namespace ObeAunQa.Modules.Accreditation.Application;

// VersionId null: the programme's current version.
public sealed record CreateSelfAssessmentRequest(long? VersionId, string? Title);

// A person's edit of one criterion. Each part is plain text, one statement per line, references written as [E12] or [D3].
public sealed record UpdateReportSectionRequest(
    int Revision,
    string? Situation,
    string? Strengths,
    string? Weaknesses,
    string? Improvements,
    string? MissingEvidence,
    int? Rating,
    string? RatingRationale);

public sealed record ReportRevisionRequest(int Revision);
