namespace ObeAunQa.Modules.Accreditation.Application;

public interface IGapRepository
{
    Task<IReadOnlyList<GapCriterion>> CriteriaAsync(long frameworkId, CancellationToken ct);

    // The SAR the dossier is judged on: the most recent one cut at its confirmed outline (claims come per requirement).
    Task<long?> LatestReadySarAsync(long accreditationId, CancellationToken ct);

    Task<IReadOnlyList<GapClaim>> ClaimsAsync(long sarId, CancellationToken ct);

    Task<IReadOnlyList<GapEvidence>> EvidenceAsync(long accreditationId, CancellationToken ct);

    // The SAR check of each requirement of a SAR, with the effective verdict (reviewer, else AI) of every checkpoint.
    Task<IReadOnlyList<GapRubricRow>> RubricAsync(long sarId, CancellationToken ct);
}
