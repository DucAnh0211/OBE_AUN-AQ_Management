namespace ObeAunQa.Modules.Curriculum.Application;

/// <param name="UnassessedClos">CLO chưa có đầu điểm nào đánh giá.</param>
/// <param name="UncoveredPlos">PLO gắn với học phần nhưng chưa có CLO đã được đánh giá nào liên kết tới.</param>
public sealed record AssessmentCoverageItem(long CourseId, string CourseCode, string CourseName, int ComponentCount, IReadOnlyList<string> UnmappedComponents,
    IReadOnlyList<string> UnassessedClos, IReadOnlyList<string>? UncoveredPlos = null);
