namespace ObeAunQa.Modules.Accreditation.Application;

// Request of the SV4 AI service for one criterion of the self-assessment report (Python: classification/report.py).
public sealed record ReportAiRequirement(string Code, string Statement, string Status, IReadOnlyList<string> Checkpoints);

public sealed record ReportAiSource(string Ref, string Title, string Kind, string? Detail, IReadOnlyList<string> Requirements);

public sealed record ReportAiRequest(
    string ProgramName,
    string FrameworkVersion,
    string CriterionCode,
    string CriterionTitle,
    IReadOnlyList<ReportAiRequirement> Requirements,
    IReadOnlyList<ReportAiSource> Sources,
    IReadOnlyList<string> SarClaims);

public sealed record ReportAiResult(
    string? Model,
    string? PromptVersion,
    IReadOnlyList<ReportStatement>? Situation,
    IReadOnlyList<ReportStatement>? Strengths,
    IReadOnlyList<ReportStatement>? Weaknesses,
    IReadOnlyList<ReportStatement>? Improvements,
    IReadOnlyList<string>? MissingEvidence,
    int Rating,
    string? RatingRationale,
    int Dropped,
    AiUsage? Usage);
