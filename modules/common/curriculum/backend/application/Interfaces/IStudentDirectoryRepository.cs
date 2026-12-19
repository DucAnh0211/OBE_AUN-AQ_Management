namespace ObeAunQa.Modules.Curriculum.Application;

public interface IStudentDirectoryRepository
{
    Task<PagedResult<StudentInfo>> StudentsAsync(long universityId, int page, string? search, CancellationToken ct);
    Task<StudentInfo> StudentAsync(long universityId, long id, CancellationToken ct);
    Task<StudentInfo?> StudentByUserAsync(long userId, CancellationToken ct);
    Task<StudentInfo> UpdateStudentAsync(long universityId, long id, UpdateStudent request, CancellationToken ct);
    Task<StudentTranscript> TranscriptAsync(long studentId, CancellationToken ct);
}
