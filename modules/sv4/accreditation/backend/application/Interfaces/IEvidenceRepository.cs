using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Application;

public interface IEvidenceRepository
{
    Task<ProgramAccreditation?> FindRoundAsync(long accreditationId, CancellationToken ct);

    // Evidence of one round with its edges.
    Task<Evidence?> FindAsync(long accreditationId, long id, bool tracking, CancellationToken ct);

    // The live (active or temporary) record holding a code in a round, tracked.
    Task<Evidence?> FindLiveByCodeAsync(long accreditationId, string code, CancellationToken ct);

    // Active LMS evidence of one source in a round, tracked with edges.
    Task<IReadOnlyList<Evidence>> LiveLmsAsync(long accreditationId, string source, CancellationToken ct);

    Task<string?> PayloadAsync(long accreditationId, long id, CancellationToken ct);

    Task<(IReadOnlyList<Evidence> Items, long Total)> SearchAsync(long accreditationId, EvidenceSearchFilter filter, int page, int pageSize, CancellationToken ct);

    Task<IReadOnlyDictionary<long, string>> RequirementCodesAsync(long frameworkId, CancellationToken ct);

    // File names of a page of document evidence, in one query (the list shows and downloads them by name).
    Task<IReadOnlyDictionary<Guid, string>> FileNamesAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct);

    Task<bool> ClaimBelongsToRoundAsync(long claimId, long accreditationId, CancellationToken ct);

    Task<IReadOnlyList<EvidenceExpectationInfo>> ExpectationsAsync(long frameworkId, CancellationToken ct);

    void Add(Evidence evidence);

    // Runs the action and a final save in one serializable transaction; the action may save intermediate steps.
    Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct);

    Task SaveAsync(CancellationToken ct);
}
