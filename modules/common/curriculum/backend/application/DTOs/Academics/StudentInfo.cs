namespace ObeAunQa.Modules.Curriculum.Application;

/// <param name="ProgramVersionId">Phiên bản CTĐT sinh viên học; gắn khi sinh viên đăng ký lớp học phần lần đầu.</param>
public sealed record StudentInfo(long Id, string StudentCode, string FullName, string? CohortCode, string Status, long? ProgramVersionId, long? UserId);
