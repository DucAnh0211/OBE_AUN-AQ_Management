using Microsoft.EntityFrameworkCore;
namespace ObeAunQa.Modules.Curriculum.Infrastructure;

/// <summary>
/// Gives lecturer accounts created before codes were generated a profile with the next GV code of their school.
/// Runs after every schema has migrated (it reads security.users); idempotent. Student accounts are left alone:
/// their imported record may already exist under the real student code and is linked by hand.
/// </summary>
public static class AcademicAccountBackfill
{
    public static Task<int> LecturerCodesAsync(CurriculumDbContext db, CancellationToken ct = default) => db.Database.ExecuteSqlRawAsync("""
        INSERT INTO curriculum.lecturer_profiles ("UserId", "LecturerCode", "DepartmentId", "AcademicTitle", "Degree", "UpdatedAt", school_id)
        SELECT u.id,
               'GV' || lpad((COALESCE(last.number, 0) + row_number() OVER (PARTITION BY u.school_id ORDER BY u.id))::text, 5, '0'),
               NULL, NULL, NULL, now(), u.school_id
        FROM security.users u
        LEFT JOIN (SELECT school_id, max(substr("LecturerCode", 3)::int) AS number
                   FROM curriculum.lecturer_profiles WHERE "LecturerCode" ~ '^GV[0-9]{{5}}$' GROUP BY school_id) last ON last.school_id = u.school_id
        WHERE u.role = 'lecturer' AND u.school_id IS NOT NULL
          AND NOT EXISTS (SELECT 1 FROM curriculum.lecturer_profiles p WHERE p."UserId" = u.id)
        """, ct);
}
