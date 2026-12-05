namespace ObeAunQa.Modules.Accreditation.Domain.Rules;

// What the academic (QLHT) module can export as evidence, and which AUN-QA v4.0 requirements it speaks to.
// This is the direct layer 1 → layer 3 link that does not depend on the SAR. The mapping is a design choice of
// this project, read from the requirement statements; the AUN guide itself does not prescribe it.
public static class LmsSourceCatalog
{
    public sealed record Entry(string Source, string Title, bool NeedsSnapshot, IReadOnlyList<string> RequirementCodes);

    public static readonly IReadOnlyList<Entry> All =
    [
        // 1.1 ELOs formulated with a taxonomy; 1.3 generic and specific outcomes; 2.1 programme specification.
        new(EvidenceCodes.LmsSources.PloCatalog, "Danh mục chuẩn đầu ra CTĐT (PLO)", false, ["1.1", "1.3", "2.1"]),
        // 1.2 course outcomes aligned to programme outcomes; 2.2 constructive alignment; 2.4 contribution of each course.
        new(EvidenceCodes.LmsSources.CloPloMatrix, "Ma trận học phần–PLO và CLO–PLO", false, ["1.2", "2.2", "2.4"]),
        // 2.1 specifications of all courses; 2.5 logical structure and sequencing.
        new(EvidenceCodes.LmsSources.CourseList, "Danh sách học phần của CTĐT", false, ["2.1", "2.5"]),
        // 4.1 variety of assessment methods aligned to outcomes; 4.5 assessment measures the outcomes.
        new(EvidenceCodes.LmsSources.AssessmentScheme, "Cơ cấu đánh giá học phần và liên kết CLO", false, ["4.1", "4.5"]),
        // 1.5 outcomes achieved by the students; 4.5 assessment measures the outcomes.
        new(EvidenceCodes.LmsSources.OutcomeSnapshot, "Kết quả đạt CLO/PLO (snapshot chính thức)", true, ["1.5", "4.5"]),
        // 6.3 monitoring of student progress and academic performance.
        new(EvidenceCodes.LmsSources.GpaSummary, "Tổng hợp GPA theo học kỳ trong phạm vi snapshot", true, ["6.3"]),
    ];

    public static Entry? Find(string? source) => All.SingleOrDefault(e => e.Source == source);
}
