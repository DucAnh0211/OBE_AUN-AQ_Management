namespace ObeAunQa.Modules.Accreditation.Application;

// UC24: completeness of one accreditation dossier, per AUN-QA requirement.
public sealed record GapReport(
    long AccreditationId,
    long ProgramId,
    string ProgramCode,
    string ProgramName,
    long FrameworkId,
    string FrameworkCode,
    string FrameworkVersion,
    string RoundStatus,
    DateOnly AssessedOn,
    SarDocumentResponse? Sar,
    GapSummary Summary,
    IReadOnlyList<GapCriterionReport> Criteria);
