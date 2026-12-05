using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Curriculum.Domain.Entities;
using ObeAunQa.Modules.Curriculum.Infrastructure;
namespace ObeAunQa.Modules.Knowledge.Infrastructure;

/// <summary>Chatbot-only read scopes over curriculum data. School isolation comes from CurriculumDbContext's query filters.</summary>
public sealed class ChatAcademicScope(CurriculumDbContext db)
{
    /// <summary>Program courses a lecturer may ask about: owned by their department, or with an offering they teach.</summary>
    public async Task<HashSet<long>> LecturerCoursesAsync(long userId, CancellationToken ct)
    {
        var department = await db.Set<LecturerProfile>().AsNoTracking().Where(p => p.UserId == userId)
            .Select(p => p.DepartmentId).SingleOrDefaultAsync(ct);
        var taught = db.Set<CourseOffering>().Where(o => o.Lecturers.Any(l => l.UserId == userId)).Select(o => o.ProgramCourseId);
        var ids = await db.ProgramCourses.AsNoTracking()
            .Where(c => c.ArchivedAt == null && (department != null && c.Course.DepartmentId == department || taught.Contains(c.Id)))
            .Select(c => c.Id).ToArrayAsync(ct);
        return ids.ToHashSet();
    }

    /// <summary>Programs and versions that contain at least one of the given courses.</summary>
    public async Task<(HashSet<long> Programs, HashSet<long> Versions)> ContainingAsync(IReadOnlyCollection<long> courseIds, CancellationToken ct)
    {
        if (courseIds.Count == 0) return ([], []);
        var rows = await db.ProgramCourses.AsNoTracking().Where(c => courseIds.Contains(c.Id))
            .Select(c => new { c.ProgramVersionId, c.ProgramVersion.ProgramId }).Distinct().ToArrayAsync(ct);
        return (rows.Select(r => r.ProgramId).ToHashSet(), rows.Select(r => r.ProgramVersionId).ToHashSet());
    }

    /// <summary>Course offerings, newest period first; a lecturer only sees offerings they teach.</summary>
    public async Task<object> OfferingsAsync(long? lecturerId, long? versionId, string? period, string? search, int page, CancellationToken ct)
    {
        var query = db.Set<CourseOffering>().AsNoTracking().Where(o => o.ProgramCourse.ArchivedAt == null);
        if (lecturerId is long lecturer) query = query.Where(o => o.Lecturers.Any(l => l.UserId == lecturer));
        if (versionId is long version) query = query.Where(o => o.ProgramVersionId == version);
        if (!string.IsNullOrWhiteSpace(period)) query = query.Where(o => o.AcademicPeriod == period.Trim());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(o => o.Code.ToLower().Contains(term) || o.GroupName.ToLower().Contains(term)
                || o.ProgramCourse.CourseCodeSnapshot.ToLower().Contains(term) || o.ProgramCourse.CourseNameSnapshot.ToLower().Contains(term));
        }
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(o => o.AcademicPeriod).ThenBy(o => o.Code).ThenBy(o => o.Id)
            .Skip((page - 1) * 25).Take(25)
            .Select(o => new
            {
                offeringId = o.Id, versionId = o.ProgramVersionId, courseId = o.ProgramCourseId, code = o.Code, groupName = o.GroupName,
                academicPeriod = o.AcademicPeriod, subjectCode = o.ProgramCourse.CourseCodeSnapshot, subjectName = o.ProgramCourse.CourseNameSnapshot,
                credits = o.ProgramCourse.Credits, gradeStatus = o.GradeStatus,
                studentCount = db.Set<CourseEnrollment>().Count(e => e.OfferingId == o.Id),
            }).ToArrayAsync(ct);
        return new { items, page, pageSize = 25, totalItems = total, hasMore = page * 25 < total };
    }
}
