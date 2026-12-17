using ObeAunQa.SharedKernel;
namespace ObeAunQa.Modules.Curriculum.Application;

/// <summary>
/// Sinh viên tự đăng ký lớp học phần thuộc CTĐT được gán (phiên bản hiện hành đã công bố), trong đợt admin mở đăng ký,
/// rồi theo dõi cơ cấu điểm, CLO/PLO và kết quả của mình. Nhà trường không thêm sinh viên vào lớp thay sinh viên.
/// </summary>
public sealed class CourseRegistrationService(ICourseRegistrationRepository repository, IAcademicRepository academics,
    ICurrentUser user, IAccessControlService access, CourseOfferingService offerings)
{
    private void Student() { if (user.Role != SystemRoles.Student) throw new AcademicAccessException(); }

    public async Task<IReadOnlyList<RegistrationOffering>> OpenOfferingsAsync(string? search, CancellationToken ct)
    {
        Student();
        var programs = await access.GetReadableProgramIdsAsync(ct);
        if (programs.Length == 0) return [];
        var rows = await repository.OpenOfferingsAsync(user.UserId, programs, CurriculumValidator.ListQuery(1, 50, search).Search, ct);
        var readable = new HashSet<long>();
        foreach (var version in rows.Select(r => r.Offering.VersionId).Distinct())
            if (await access.CanReadVersionAsync(version, ct)) readable.Add(version);
        var visible = rows.Where(r => readable.Contains(r.Offering.VersionId)).ToArray();
        var named = await offerings.Named(visible.Select(r => r.Offering).ToArray(), ct);
        return visible.Zip(named, (r, o) => r with { Offering = o }).ToArray();
    }

    public async Task<IReadOnlyList<MyCourseOffering>> MyOfferingsAsync(CancellationToken ct)
    {
        Student();
        var rows = await repository.MyOfferingsAsync(user.UserId, ct);
        var named = await offerings.Named(rows.Select(r => r.Offering).ToArray(), ct);
        return rows.Zip(named, (r, o) => r with { Offering = o }).ToArray();
    }

    public async Task<MyCourseOfferingDetail> MyOfferingAsync(long offeringId, CancellationToken ct)
    {
        Student();
        var (summary, clos, scores) = await repository.MyOfferingAsync(user.UserId, offeringId, ct);
        var offering = (await offerings.Named([summary.Offering], ct))[0];
        var scheme = await academics.SchemeAsync(offering.VersionId, offering.ProgramCourseId, ct);
        return new(summary with { Offering = offering }, scheme, clos, scores);
    }

    public async Task<IReadOnlyList<MyCourseOffering>> RegisterAsync(long offeringId, CancellationToken ct)
    {
        Student();
        var version = await repository.OfferingVersionAsync(offeringId, ct) ?? throw new CurriculumNotFoundException("lớp học phần", offeringId);
        // Only offerings of the program the student is assigned to (its current published version).
        if (!await access.CanReadVersionAsync(version, ct))
            throw new CurriculumConflictException("program_not_assigned", "Lớp học phần không thuộc chương trình đào tạo bạn được gán.");
        await repository.RegisterAsync(user.UserId, offeringId, ct);
        return await MyOfferingsAsync(ct);
    }

    public async Task<IReadOnlyList<MyCourseOffering>> CancelAsync(long offeringId, CancellationToken ct)
    {
        Student();
        await repository.CancelAsync(user.UserId, offeringId, ct);
        return await MyOfferingsAsync(ct);
    }
}
