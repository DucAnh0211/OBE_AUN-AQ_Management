namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record GapRequirementReport(
    long Id,
    string Code,
    string Statement,
    string Status,
    int Claims,
    int AcceptedClaims,
    int Documents,
    int LmsData,
    int Excerpts,
    int PendingReview,
    GapRubricSummary? Rubric = null);
