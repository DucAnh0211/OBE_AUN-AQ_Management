using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Curriculum.Application;
using ObeAunQa.Modules.Curriculum.Domain;
using ObeAunQa.Modules.Curriculum.Domain.Entities;
namespace ObeAunQa.Modules.Curriculum.Infrastructure;

/// <summary>Student self-registration. The student record is the one linked to the signed-in account.</summary>
internal sealed class EfCourseRegistrationRepository(CurriculumDbContext db, CurriculumWriteSession writes) : ICourseRegistrationRepository
{
    private const string NotLinked = "Tài khoản chưa được liên kết với hồ sơ sinh viên. Liên hệ phòng đào tạo.";

    private IQueryable<CourseOffering> Open => db.Set<CourseOffering>().AsNoTracking().Where(o => o.RegistrationOpen && o.GradeStatus == AcademicCodes.Draft
        && o.ProgramCourse.ArchivedAt == null && o.ProgramCourse.ProgramVersion.ArchivedAt == null);

    public Task<long?> OfferingVersionAsync(long offeringId, CancellationToken ct) =>
        db.Set<CourseOffering>().AsNoTracking().Where(o => o.Id == offeringId).Select(o => (long?)o.ProgramVersionId).SingleOrDefaultAsync(ct);

    private Task<AcademicStudent?> StudentAsync(long userId, CancellationToken ct) =>
        db.Set<AcademicStudent>().SingleOrDefaultAsync(s => s.UserId == userId, ct);

    public async Task<IReadOnlyList<RegistrationOffering>> OpenOfferingsAsync(long userId, IReadOnlyCollection<long> programIds, string? search, CancellationToken ct)
    {
        var ids = programIds.ToArray();
        var query = Open.Where(o => ids.Contains(o.ProgramCourse.ProgramVersion.ProgramId));
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(o => EF.Functions.ILike(o.Code, "%" + search + "%")
            || EF.Functions.ILike(o.ProgramCourse.CourseCodeSnapshot, "%" + search + "%") || EF.Functions.ILike(o.ProgramCourse.CourseNameSnapshot, "%" + search + "%"));
        query = query.OrderBy(o => o.AcademicPeriod).ThenBy(o => o.ProgramCourse.CourseCodeSnapshot).ThenBy(o => o.GroupName).Take(200);
        var rows = (await EfCourseOfferingRepository.Project(db, query).ToArrayAsync(ct)).Select(o => o with { StatusNote = null }).ToArray();
        var offeringIds = rows.Select(r => r.Id).ToArray();
        var programs = await db.Set<CourseOffering>().AsNoTracking().Where(o => offeringIds.Contains(o.Id))
            .Select(o => new { o.Id, o.ProgramCourse.ProgramVersion.Program.Name }).ToDictionaryAsync(o => o.Id, o => o.Name, ct);
        var student = await StudentAsync(userId, ct);
        var registered = student is null ? [] : (await db.Set<CourseEnrollment>().AsNoTracking()
            .Where(e => e.StudentId == student.Id && offeringIds.Contains(e.OfferingId)).Select(e => e.OfferingId).ToArrayAsync(ct)).ToHashSet();
        return rows.Select(r => new RegistrationOffering(r, programs.GetValueOrDefault(r.Id) ?? "", registered.Contains(r.Id),
            r.Capacity is int c && r.StudentCount >= c)).ToArray();
    }

    public async Task<IReadOnlyList<MyCourseOffering>> MyOfferingsAsync(long userId, CancellationToken ct)
    {
        var student = await StudentAsync(userId, ct);
        if (student is null) return [];
        var enrollments = await db.Set<CourseEnrollment>().AsNoTracking().Where(e => e.StudentId == student.Id).ToArrayAsync(ct);
        return await Summaries(enrollments, ct);
    }

    private async Task<MyCourseOffering[]> Summaries(CourseEnrollment[] enrollments, CancellationToken ct)
    {
        var ids = enrollments.Select(e => e.OfferingId).ToArray();
        var enrollmentIds = enrollments.Select(e => e.Id).ToArray();
        // The internal reopen note is staff-only; students see the offering without it.
        var offerings = (await EfCourseOfferingRepository.Project(db, db.Set<CourseOffering>().AsNoTracking().Where(o => ids.Contains(o.Id))).ToArrayAsync(ct))
            .ToDictionary(o => o.Id, o => o with { StatusNote = null });
        var graded = (await db.Set<StudentGrade>().AsNoTracking().Where(g => enrollmentIds.Contains(g.EnrollmentId))
            .Select(g => g.EnrollmentId).Distinct().ToArrayAsync(ct)).ToHashSet();
        return enrollments.Where(e => offerings.ContainsKey(e.OfferingId))
            .OrderByDescending(e => e.AcademicPeriod).ThenBy(e => offerings[e.OfferingId].SubjectCode)
            .Select(e => {
                var o = offerings[e.OfferingId];
                var published = e.PublishedAt != null;
                return new MyCourseOffering(o, e.Id, e.AttemptKind,
                    CanCancel: o.RegistrationOpen && o.GradeStatus == AcademicCodes.Draft && !o.ReadOnly && !graded.Contains(e.Id) && e.SpecialMark is null,
                    published, published ? e.FinalScore : null, published ? e.LetterGrade : null, published ? e.GradePoint : null,
                    published ? e.Passed : null, published ? e.SpecialMark : null);
            }).ToArray();
    }

    public async Task<(MyCourseOffering Summary, IReadOnlyList<StudentCloInfo> Clos, IReadOnlyDictionary<string, decimal?>? Scores)> MyOfferingAsync(long userId, long offeringId, CancellationToken ct)
    {
        var student = await StudentAsync(userId, ct) ?? throw new CurriculumConflictException("student_not_linked", NotLinked);
        var enrollment = await db.Set<CourseEnrollment>().AsNoTracking().SingleOrDefaultAsync(e => e.StudentId == student.Id && e.OfferingId == offeringId, ct)
            ?? throw new CurriculumNotFoundException("lớp học phần bạn đã đăng ký", offeringId);
        var summary = (await Summaries([enrollment], ct)).Single();
        var clos = await db.Clos.AsNoTracking().Where(c => c.ProgramCourseId == enrollment.ProgramCourseId).OrderBy(c => c.Code)
            .Select(c => new { c.Code, c.Statement, Plos = c.CloPlos.Select(m => m.CoursePlo.Plo.Code).ToList() }).ToArrayAsync(ct);
        IReadOnlyDictionary<string, decimal?>? scores = null;
        // Component scores are shown to the student once the gradebook is published, like the final result.
        if (summary.Published)
        {
            var components = await db.Set<AssessmentComponent>().AsNoTracking().Where(c => c.ProgramCourseId == enrollment.ProgramCourseId)
                .OrderBy(c => c.DisplayOrder).Select(c => new { c.Id, c.Code }).ToArrayAsync(ct);
            var grades = await db.Set<StudentGrade>().AsNoTracking().Where(g => g.EnrollmentId == enrollment.Id).ToDictionaryAsync(g => g.ComponentId, g => g.Score, ct);
            scores = components.ToDictionary(c => c.Code, c => grades.TryGetValue(c.Id, out var s) ? (decimal?)s : null);
        }
        return (summary, clos.Select(c => new StudentCloInfo(c.Code, c.Statement, c.Plos.Distinct().Order(StringComparer.Ordinal).ToArray())).ToArray(), scores);
    }

    public Task RegisterAsync(long userId, long offeringId, CancellationToken ct) => writes.RunAsync(async () => {
        var versionId = await OfferingVersionAsync(offeringId, ct) ?? throw new CurriculumNotFoundException("lớp học phần", offeringId);
        // Locking the version serializes registrations, so capacity cannot be exceeded by concurrent requests.
        await writes.LockVersionAsync(versionId, ct);
        var offering = await db.Set<CourseOffering>().SingleAsync(o => o.Id == offeringId, ct);
        if (!offering.RegistrationOpen) throw new CurriculumConflictException("registration_closed", "Lớp học phần chưa mở hoặc đã đóng đăng ký.");
        if (offering.GradeStatus != AcademicCodes.Draft) throw new CurriculumConflictException("grades_not_draft", "Lớp học phần đã nộp hoặc công bố điểm, không thể đăng ký.");
        if (!await db.ProgramCourses.AnyAsync(c => c.Id == offering.ProgramCourseId && c.ArchivedAt == null, ct))
            throw new CurriculumNotFoundException("học phần đang hoạt động", offering.ProgramCourseId);
        var student = await StudentAsync(userId, ct) ?? throw new CurriculumConflictException("student_not_linked", NotLinked);
        if (student.UniversityId != await db.UniversityOfVersionAsync(versionId, ct))
            throw new CurriculumConflictException("other_school", "Lớp học phần không thuộc trường của bạn.");
        if (await db.Set<CourseEnrollment>().AnyAsync(e => e.StudentId == student.Id && e.OfferingId == offering.Id, ct))
            throw new CurriculumConflictException("already_enrolled", "Bạn đã đăng ký lớp học phần này.");
        if (await EnrollmentWriter.BlockerAsync(db, offering, student, ct) is string blocker) throw new CurriculumConflictException("enroll_blocked", blocker);
        if (await EnrollmentWriter.OverCapacityAsync(db, offering, 1, ct)) throw new CurriculumConflictException("offering_full", $"Lớp học phần đã đủ sĩ số tối đa {offering.Capacity}.");
        // The first registration places the student in the program version they study.
        student.ProgramVersionId ??= versionId;
        await EnrollmentWriter.AddAsync(db, offering, student, ct);
        return true;
    }, ct);

    public Task CancelAsync(long userId, long offeringId, CancellationToken ct) => writes.RunAsync(async () => {
        var versionId = await OfferingVersionAsync(offeringId, ct) ?? throw new CurriculumNotFoundException("lớp học phần", offeringId);
        await writes.LockVersionAsync(versionId, ct);
        var offering = await db.Set<CourseOffering>().SingleAsync(o => o.Id == offeringId, ct);
        var student = await StudentAsync(userId, ct) ?? throw new CurriculumConflictException("student_not_linked", NotLinked);
        var enrollment = await db.Set<CourseEnrollment>().SingleOrDefaultAsync(e => e.StudentId == student.Id && e.OfferingId == offering.Id, ct)
            ?? throw new CurriculumNotFoundException("lớp học phần bạn đã đăng ký", offeringId);
        if (!offering.RegistrationOpen || offering.GradeStatus != AcademicCodes.Draft)
            throw new CurriculumConflictException("registration_closed", "Đợt đăng ký đã đóng, không thể hủy đăng ký. Liên hệ phòng đào tạo.");
        if (enrollment.SpecialMark is not null || await db.Set<StudentGrade>().AnyAsync(g => g.EnrollmentId == enrollment.Id, ct)
            || await db.Set<GradeChange>().AnyAsync(g => g.EnrollmentId == enrollment.Id, ct)
            || await db.Set<GradeCorrectionRequest>().AnyAsync(g => g.EnrollmentId == enrollment.Id, ct))
            throw new CurriculumConflictException("enrollment_has_grades", "Giảng viên đã nhập điểm cho bạn ở lớp này, không thể hủy đăng ký.");
        db.Remove(enrollment);
        return true;
    }, ct);
}
