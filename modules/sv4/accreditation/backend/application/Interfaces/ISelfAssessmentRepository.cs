using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Application;

// accreditation.self_assessment_reports / self_assessment_sections: the AI-drafted self-assessment reports of a round.
public interface ISelfAssessmentRepository
{
    Task<IReadOnlyList<SelfAssessmentSummary>> ListAsync(long accreditationId, CancellationToken ct);

    // With its sections, ordered by criterion. Tracking for an update.
    Task<SelfAssessmentReport?> FindAsync(long accreditationId, long reportId, bool tracking, CancellationToken ct);

    Task<long> AddAsync(SelfAssessmentReport report, CancellationToken ct);

    Task DeleteAsync(SelfAssessmentReport report, CancellationToken ct);

    // Saves tracked changes; a section changed by someone else meanwhile is a conflict.
    Task SaveAsync(CancellationToken ct);

    // Title and code of evidence of the round by id (any status), to label references a person adds.
    Task<IReadOnlyDictionary<long, (string Title, string? Code, string Kind)>> EvidenceAsync(long accreditationId, IReadOnlyCollection<long> ids, CancellationToken ct);
}
