namespace ObeAunQa.Modules.Curriculum.Application;

/// <param name="CloCodes">CLO của học phần.</param>
/// <param name="PloCodes">PLO đã gắn với học phần (mapping học phần–PLO).</param>
/// <param name="CloPlos">Mapping CLO → các PLO, để kiểm tra cơ cấu điểm phủ đủ PLO.</param>
public sealed record AssessmentScheme(long CourseId, int Revision, bool Locked, IReadOnlyList<AssessmentComponentInput> Components, IReadOnlyList<string>? CloCodes = null,
    IReadOnlyList<string>? PloCodes = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? CloPlos = null)
{
    public OutcomeGaps Gaps() => AcademicValidator.Gaps(Components, CloCodes ?? [], PloCodes, CloPlos);
}
