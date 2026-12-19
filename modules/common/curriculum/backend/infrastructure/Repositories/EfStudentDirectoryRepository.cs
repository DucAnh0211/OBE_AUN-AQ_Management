using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Curriculum.Application;
using ObeAunQa.Modules.Curriculum.Domain;
using ObeAunQa.Modules.Curriculum.Domain.Entities;
namespace ObeAunQa.Modules.Curriculum.Infrastructure;

internal sealed class EfStudentDirectoryRepository(CurriculumDbContext db, CurriculumWriteSession writes) : IStudentDirectoryRepository
{
    private static IQueryable<StudentInfo> StudentInfos(IQueryable<AcademicStudent> query) => query.Select(s => new StudentInfo(s.Id, s.StudentCode, s.FullName, s.CohortCode, s.Status,
        s.ProgramVersionId, s.UserId));
    public async Task<PagedResult<StudentInfo>> StudentsAsync(long universityId, int page, string? search, CancellationToken ct)
    {
        var query = db.Set<AcademicStudent>().AsNoTracking().Where(s => s.UniversityId == universityId);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(s => EF.Functions.ILike(s.StudentCode, "%" + search + "%") || EF.Functions.ILike(s.FullName, "%" + search + "%"));
        var total = await query.LongCountAsync(ct);
        var rows = await StudentInfos(query.OrderBy(s => s.StudentCode).Skip((page - 1) * 50).Take(50)).ToArrayAsync(ct);
        return PagedResult<StudentInfo>.Create(rows, page, 50, total);
    }
    public async Task<StudentInfo> StudentAsync(long universityId, long id, CancellationToken ct) =>
        await StudentInfos(db.Set<AcademicStudent>().AsNoTracking().Where(s => s.Id == id && s.UniversityId == universityId)).SingleOrDefaultAsync(ct)
        ?? throw new CurriculumNotFoundException("sinh viên", id);
    public Task<StudentInfo?> StudentByUserAsync(long userId, CancellationToken ct) =>
        StudentInfos(db.Set<AcademicStudent>().AsNoTracking().Where(s => s.UserId == userId)).SingleOrDefaultAsync(ct);
    public async Task<StudentInfo> UpdateStudentAsync(long universityId, long id, UpdateStudent request, CancellationToken ct)
    {
        await writes.RunAsync(async () => {
            var row = await db.Set<AcademicStudent>().SingleOrDefaultAsync(s => s.Id == id && s.UniversityId == universityId, ct) ?? throw new CurriculumNotFoundException("sinh viên", id);
            if (request.UserId is long account && await db.Set<AcademicStudent>().AnyAsync(s => s.UserId == account && s.Id != id, ct))
                throw new CurriculumConflictException("student_account_linked", "Tài khoản này đã được liên kết với hồ sơ sinh viên khác.");
            row.FullName = request.FullName; row.CohortCode = request.CohortCode; row.Status = request.Status; row.UserId = request.UserId;
            return true;
        }, ct);
        return await StudentAsync(universityId, id, ct);
    }
    public async Task<StudentTranscript> TranscriptAsync(long studentId, CancellationToken ct)
    {
        var student = await db.Set<AcademicStudent>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == studentId, ct) ?? throw new CurriculumNotFoundException("sinh viên", studentId);
        var info = await StudentAsync(student.UniversityId, studentId, ct);
        var (policy, _) = await db.RulesAsync(student.UniversityId, ct);
        var rows = await (from e in db.Set<CourseEnrollment>().AsNoTracking()
            join o in db.Set<CourseOffering>() on e.OfferingId equals o.Id
            join c in db.ProgramCourses on e.ProgramCourseId equals c.Id
            where e.StudentId == studentId && e.PublishedAt != null && o.GradeStatus == AcademicCodes.Published
            select new { e.AcademicPeriod, c.CourseId, c.CourseCodeSnapshot, c.CourseNameSnapshot, c.Credits, c.CountsTowardGpa, o.Code,
                e.FinalScore, e.LetterGrade, e.GradePoint, e.Passed, e.AttemptKind }).ToArrayAsync(ct);
        var attempts = rows.Select(r => (Row: r, Attempt: new TranscriptAttempt(r.CourseId, r.AcademicPeriod, r.Credits, r.CountsTowardGpa, r.GradePoint, r.Passed))).ToArray();
        var chosen = attempts.GroupBy(a => a.Row.CourseId).Select(g => GpaRules.Chosen(g.Select(a => a.Attempt), policy.RetakePolicy)).OfType<TranscriptAttempt>().ToHashSet();
        var semesters = attempts.GroupBy(a => a.Row.AcademicPeriod).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new TranscriptSemester(g.Key,
            g.OrderBy(a => a.Row.CourseCodeSnapshot).Select(a => new TranscriptRow(a.Row.AcademicPeriod, a.Row.CourseCodeSnapshot, a.Row.CourseNameSnapshot, a.Row.Credits,
                a.Row.CountsTowardGpa, a.Row.Code, a.Row.FinalScore, a.Row.LetterGrade, a.Row.GradePoint, a.Row.Passed, a.Row.AttemptKind, chosen.Contains(a.Attempt))).ToArray(),
            GpaRules.Semester(g.Select(a => a.Attempt), policy.GpaDecimals))).ToArray();
        var cumulative = GpaRules.Cumulative(attempts.Select(a => a.Attempt), policy.RetakePolicy, policy.GpaDecimals);
        return new StudentTranscript(info, semesters, cumulative, GpaRules.Classification(cumulative.Gpa), policy.RetakePolicy);
    }
}
