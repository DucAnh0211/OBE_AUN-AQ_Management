namespace ObeAunQa.Modules.Curriculum.Application;

/// <summary>Student self-registration in course offerings. Staff never add students to an offering.</summary>
public interface ICourseRegistrationRepository
{
    /// <summary>Program version of an offering, or null when it does not exist.</summary>
    Task<long?> OfferingVersionAsync(long offeringId, CancellationToken ct);
    /// <summary>Offerings open for registration in the given programs, with whether the student already registered.</summary>
    Task<IReadOnlyList<RegistrationOffering>> OpenOfferingsAsync(long userId, IReadOnlyCollection<long> programIds, string? search, CancellationToken ct);
    Task<IReadOnlyList<MyCourseOffering>> MyOfferingsAsync(long userId, CancellationToken ct);
    Task<(MyCourseOffering Summary, IReadOnlyList<StudentCloInfo> Clos, IReadOnlyDictionary<string, decimal?>? Scores)> MyOfferingAsync(long userId, long offeringId, CancellationToken ct);
    Task RegisterAsync(long userId, long offeringId, CancellationToken ct);
    Task CancelAsync(long userId, long offeringId, CancellationToken ct);
}
