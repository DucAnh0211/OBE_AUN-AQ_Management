namespace ObeAunQa.Modules.Accreditation.Application;

// RubricChecked: requirements of the SAR with a finished check (AI done or no SAR part); checkpoint totals over those.
public sealed record GapSummary(
    int Requirements,
    int Covered,
    int SarOnly,
    int DataOnly,
    int Empty,
    decimal CompletionRate,
    int Claims,
    int Documents,
    int LmsData,
    int Excerpts,
    int PendingReview,
    int RubricChecked = 0,
    int CheckpointsTotal = 0,
    int CheckpointsAddressed = 0,
    int CheckpointsPartial = 0,
    int CheckpointsUnclear = 0);
