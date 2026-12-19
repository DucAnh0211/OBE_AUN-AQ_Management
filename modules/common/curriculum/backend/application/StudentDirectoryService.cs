using ObeAunQa.SharedKernel;
namespace ObeAunQa.Modules.Curriculum.Application;

/// <summary>Hồ sơ sinh viên và bảng điểm/GPA theo quy chế của trường. Hồ sơ được tạo cùng tài khoản sinh viên;
/// phiên bản CTĐT gắn vào hồ sơ khi sinh viên tự đăng ký lớp học phần lần đầu.</summary>
public sealed class StudentDirectoryService(IStudentDirectoryRepository repository, UniversityService universities, ICurrentUser user, IAcademicStaffDirectory staff)
{
    private bool IsAdmin => SystemRoles.IsAdmin(user.Role);
    private void Admin() { if (!IsAdmin) throw new AcademicAccessException(); }
    /// <summary>Danh sách sinh viên toàn trường chỉ dành cho admin.</summary>
    public async Task<PagedResult<StudentInfo>> StudentsAsync(long universityId, int page, string? search, CancellationToken ct)
    {
        Admin(); await universities.GetUniversityAsync(universityId, ct);
        var q = CurriculumValidator.ListQuery(page, 50, search);
        return await repository.StudentsAsync(universityId, q.Page, q.Search, ct);
    }
    public async Task<StudentInfo> UpdateStudentAsync(long universityId, long id, UpdateStudent request, CancellationToken ct)
    {
        Admin(); var input = AcademicValidator.StudentProfile(request);
        if (input.UserId is long account && await staff.FindAccountAsync(account, SystemRoles.Student, ct) is null)
            AcademicValidator.Invalid("userId", "Chỉ liên kết với tài khoản sinh viên đang hoạt động.");
        return await repository.UpdateStudentAsync(universityId, id, input, ct);
    }
    public Task<IReadOnlyList<AcademicStaffMember>> StudentAccountsAsync(string? search, CancellationToken ct) { Admin(); return staff.SearchAccountsAsync(SystemRoles.Student, search, ct); }
    public async Task<StudentTranscript> TranscriptAsync(long universityId, long studentId, CancellationToken ct)
    {
        var student = await repository.StudentAsync(universityId, studentId, ct);
        if (!IsAdmin && !(user.Role == SystemRoles.Student && student.UserId == user.UserId)) throw new AcademicAccessException();
        return await repository.TranscriptAsync(student.Id, ct);
    }
    public async Task<StudentTranscript> MyTranscriptAsync(CancellationToken ct)
    {
        if (user.Role != SystemRoles.Student) throw new AcademicAccessException();
        var student = await repository.StudentByUserAsync(user.UserId, ct)
            ?? throw new CurriculumConflictException("student_not_linked", "Tài khoản chưa được liên kết với hồ sơ sinh viên. Liên hệ phòng đào tạo.");
        return await repository.TranscriptAsync(student.Id, ct);
    }
}
