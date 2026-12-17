namespace ObeAunQa.SharedKernel;

/// <summary>A lecturer or student account that needs its academic record.</summary>
public sealed record AcademicAccount(long UserId, long SchoolId, string Role, string FullName);

/// <summary>
/// Gives lecturer and student accounts their academic record and generated code (lecturer profile, student record).
/// Implemented by the curriculum module so identity never writes curriculum tables directly.
/// </summary>
public interface IAcademicAccountProvisioner
{
    /// <summary>Creates the record if missing and returns its code; idempotent. Null for roles without an academic record.</summary>
    Task<string?> ProvisionAsync(AcademicAccount account, CancellationToken ct);
    /// <summary>Lecturer or student code of each account that has one.</summary>
    Task<IReadOnlyDictionary<long, string>> CodesAsync(IReadOnlyCollection<long> userIds, CancellationToken ct);
}
