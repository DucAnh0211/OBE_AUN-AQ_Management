namespace ObeAunQa.Modules.Accreditation.Application;

// Checkpoints of one requirement as they count for the dossier (reviewer verdict, else AI). CheckStatus null: not checked yet.
public sealed record GapRubricSummary(int Total, int Addressed, int Partial, int Missing, int Unclear, int Reviewed, string? CheckStatus);
