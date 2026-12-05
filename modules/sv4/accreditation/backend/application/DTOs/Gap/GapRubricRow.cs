namespace ObeAunQa.Modules.Accreditation.Application;

// Input of the gap analysis: the SAR check of one requirement, with the effective verdict of each checkpoint.
public sealed record GapRubricRow(long RequirementId, string Status, int Checkpoints, IReadOnlyList<string> Effective, int Reviewed);
