using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Curriculum.Domain.Entities;
using ObeAunQa.SharedKernel;
namespace ObeAunQa.Modules.Curriculum.Infrastructure;

/// <summary>
/// Codes are generated per school: lecturers GV00001, GV00002…; students SV + two-digit year of account creation + sequence (SV2600001).
/// A student account gets its own student record, so the account is linked from the start; adding that code to a home class reuses the record.
/// </summary>
internal sealed class AcademicAccountProvisioner(CurriculumDbContext db, CurriculumWriteSession writes) : IAcademicAccountProvisioner
{
    public const string LecturerPrefix = "GV";
    private const int Digits = 5;
    private const int LockNamespace = 0x41434354; // "ACCT"

    public static string StudentPrefix(DateTime now) => "SV" + (now.Year % 100).ToString("00");

    public Task<string?> ProvisionAsync(AcademicAccount account, CancellationToken ct) => account.Role switch
    {
        SystemRoles.Lecturer => writes.RunAsync<string?>(() => LecturerAsync(account, ct), ct),
        SystemRoles.Student => writes.RunAsync<string?>(() => StudentAsync(account, ct), ct),
        _ => Task.FromResult<string?>(null),
    };

    public async Task<IReadOnlyDictionary<long, string>> CodesAsync(IReadOnlyCollection<long> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToArray();
        if (ids.Length == 0) return new Dictionary<long, string>();
        var lecturers = await db.Set<LecturerProfile>().AsNoTracking().Where(p => ids.Contains(p.UserId))
            .Select(p => new { p.UserId, Code = p.LecturerCode }).ToListAsync(ct);
        var students = await db.Set<AcademicStudent>().AsNoTracking().Where(s => s.UserId != null && ids.Contains(s.UserId.Value))
            .Select(s => new { UserId = s.UserId!.Value, Code = s.StudentCode }).ToListAsync(ct);
        return lecturers.Concat(students).GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.First().Code);
    }

    private async Task<string?> LecturerAsync(AcademicAccount account, CancellationToken ct)
    {
        var profiles = db.Set<LecturerProfile>().IgnoreQueryFilters();
        var row = await profiles.SingleOrDefaultAsync(p => p.UserId == account.UserId, ct);
        if (!string.IsNullOrEmpty(row?.LecturerCode)) return row.LecturerCode;
        await LockAsync(account.SchoolId, 0, ct);
        var code = Next(LecturerPrefix, await profiles
            .Where(p => EF.Property<long?>(p, "SchoolId") == account.SchoolId && p.LecturerCode.Length == LecturerPrefix.Length + Digits && p.LecturerCode.StartsWith(LecturerPrefix))
            .OrderByDescending(p => p.LecturerCode).Select(p => p.LecturerCode).FirstOrDefaultAsync(ct));
        if (row is null) { row = new LecturerProfile { UserId = account.UserId }; db.Add(row); }
        row.LecturerCode = code; row.UpdatedAt = DateTime.UtcNow;
        return code;
    }

    private async Task<string?> StudentAsync(AcademicAccount account, CancellationToken ct)
    {
        var students = db.Set<AcademicStudent>().IgnoreQueryFilters();
        var linked = await students.Where(s => s.UserId == account.UserId).Select(s => s.StudentCode).SingleOrDefaultAsync(ct);
        if (linked is not null) return linked;
        await LockAsync(account.SchoolId, 1, ct);
        var prefix = StudentPrefix(DateTime.UtcNow);
        var code = Next(prefix, await students
            .Where(s => s.UniversityId == account.SchoolId && s.StudentCode.Length == prefix.Length + Digits && s.StudentCode.StartsWith(prefix))
            .OrderByDescending(s => s.StudentCode).Select(s => s.StudentCode).FirstOrDefaultAsync(ct));
        db.Add(new AcademicStudent { UniversityId = account.SchoolId, StudentCode = code, FullName = account.FullName, Status = "studying", UserId = account.UserId, CreatedAt = DateTime.UtcNow });
        return code;
    }

    // Serializes code allocation per school and kind; released when the surrounding transaction ends.
    private Task LockAsync(long schoolId, int kind, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockNamespace + kind}, {(int)(schoolId % int.MaxValue)})", ct);

    // Codes of the generated shape share one length, so the largest string is the largest number.
    private static string Next(string prefix, string? last) =>
        prefix + ((last is not null && int.TryParse(last.AsSpan(prefix.Length), out var n) ? n : 0) + 1).ToString(new string('0', Digits));
}
