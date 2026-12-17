using System.Globalization;
using System.Text.Json;
using ObeAunQa.Modules.Curriculum.Application;

namespace ObeAunQa.Modules.Accreditation.Application;

// Programme figures the AI report may cite as "D…": structure, outcome mapping, assessment coverage and, when an official
// programme-wide snapshot exists, PLO/CLO attainment and GPA. Computed once, when the report is created, and frozen with it.
public static class SelfAssessmentFacts
{
    public const int MaxPlos = 25;
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static IReadOnlyList<ReportFact> Build(CurriculumReportSnapshot s, IReadOnlyList<AssessmentCoverageItem> coverage,
        OutcomeSnapshotResponse? snapshot, string? snapshotNote)
    {
        var facts = new List<ReportFact>();
        void Add(string group, string text) => facts.Add(new("D" + (facts.Count + 1), group, text));

        var courses = s.Courses.Where(c => c.ArchivedAt == null).ToArray();
        var courseIds = courses.Select(c => c.Id).ToHashSet();
        var clos = s.Clos.Where(c => courseIds.Contains(c.ProgramCourseId)).ToArray();
        var mappings = s.CourseMappings.Where(m => courseIds.Contains(m.ProgramCourseId)).ToArray();
        const string structure = "Cấu trúc CTĐT";
        Add(structure, $"CTĐT {s.Program.Code} – {s.Program.Name}, phiên bản {s.Version.VersionCode} (trạng thái {s.Version.Status}): "
            + $"{courses.Length} học phần, tổng {courses.Sum(c => c.Credits)} tín chỉ.");
        Add(structure, $"CTĐT có {s.Plos.Count} chuẩn đầu ra (PLO) và {clos.Length} chuẩn đầu ra học phần (CLO) thuộc "
            + $"{clos.Select(c => c.ProgramCourseId).Distinct().Count()} học phần.");

        const string outcomes = "Chuẩn đầu ra";
        foreach (var plo in s.Plos.OrderBy(p => p.Code, StringComparer.Ordinal).Take(MaxPlos))
            Add(outcomes, $"{plo.Code}: {SelfAssessmentRules.Cut(SelfAssessmentRules.Clean(plo.Statement), 400)}"
                + (plo.LevelCode is { Length: > 0 } level ? $" (mức {level})" : ""));
        if (s.Plos.Count > MaxPlos) Add(outcomes, $"Còn {s.Plos.Count - MaxPlos} PLO khác không liệt kê.");
        var support = s.Plos.OrderBy(p => p.Code, StringComparer.Ordinal).Select(p =>
        {
            var rows = mappings.Where(m => m.PloId == p.Id).ToArray();
            return (p.Code, Total: rows.Length, X: rows.Count(r => r.WeightCode == "X"), Y: rows.Count(r => r.WeightCode == "Y"));
        }).ToArray();
        if (support.Length > 0)
            Add(outcomes, "Số học phần hỗ trợ từng PLO (mức đóng góp cao X / thấp Y): "
                + string.Join("; ", support.Select(x => $"{x.Code} {x.Total} (X {x.X}, Y {x.Y})")) + ".");
        var unsupported = support.Where(x => x.Total == 0).Select(x => x.Code).ToArray();
        Add(outcomes, unsupported.Length == 0 ? "Mọi PLO đều có ít nhất một học phần hỗ trợ."
            : $"PLO chưa có học phần nào hỗ trợ: {string.Join(", ", unsupported)}.");
        var unmapped = clos.Where(c => s.CloMappings.All(m => m.CloId != c.Id)).ToArray();
        Add(outcomes, unmapped.Length == 0 ? "Mọi CLO đều liên kết với ít nhất một PLO."
            : $"{unmapped.Length}/{clos.Length} CLO chưa liên kết PLO.");

        const string assessment = "Đánh giá người học";
        if (coverage.Count > 0)
        {
            var withScheme = coverage.Count(c => c.ComponentCount > 0);
            var gapClo = coverage.Where(c => c.UnassessedClos.Count > 0).Select(c => c.CourseCode).ToArray();
            var gapPlo = coverage.Where(c => (c.UncoveredPlos?.Count ?? 0) > 0).Select(c => c.CourseCode).ToArray();
            Add(assessment, $"{withScheme}/{coverage.Count} học phần đã có cơ cấu đánh giá (đầu điểm, trọng số, liên kết CLO).");
            Add(assessment, gapClo.Length == 0 ? "Mọi CLO của các học phần đều có đầu điểm đánh giá."
                : $"{gapClo.Length} học phần còn CLO chưa có đầu điểm đánh giá: {List(gapClo)}.");
            Add(assessment, gapPlo.Length == 0 ? "Mọi PLO gắn với học phần đều được ít nhất một CLO đã đánh giá dẫn tới."
                : $"{gapPlo.Length} học phần còn PLO chưa được CLO đã đánh giá nào dẫn tới: {List(gapPlo)}.");
        }

        const string results = "Kết quả học tập";
        if (snapshot is null)
        {
            Add(results, "Chưa có snapshot kết quả CLO/PLO chính thức của toàn CTĐT" + (snapshotNote is { Length: > 0 } ? $" ({snapshotNote})." : "."));
            return facts;
        }
        var r = snapshot.Result;
        var policy = r.Input.Policy;
        Add(results, $"Snapshot kết quả CLO/PLO toàn CTĐT tạo ngày {snapshot.CreatedAt.AddHours(7):dd/MM/yyyy}, trạng thái {r.Status}; "
            + $"ngưỡng đạt PLO {Number(policy.PloThreshold)}/10, ngưỡng đạt CLO {Number(policy.CloThreshold)}/10, "
            + $"chỉ tiêu {Number(policy.GroupTargetRate)}% sinh viên đạt.");
        foreach (var plo in r.Plos.OrderBy(p => p.Code, StringComparer.Ordinal).Take(MaxPlos))
            Add(results, $"{plo.Code}: {plo.AchievedCount}/{plo.EvaluatedCount} sinh viên có dữ liệu đạt"
                + (plo.AchievementRate is decimal rate ? $" ({Number(rate)}%)" : "")
                + (plo.MeanScore is decimal mean ? $", điểm trung bình {Number(mean)}/10" : "")
                + (plo.DataCoverageRate is decimal cover ? $", độ phủ dữ liệu {Number(cover)}%" : "")
                + $" — {StatusLabel(plo.Status)}.");
        if (r.Clos.Length > 0)
            Add(results, $"CLO: {r.Clos.Count(c => c.Status == "achieved")}/{r.Clos.Length} đạt chỉ tiêu, "
                + $"{r.Clos.Count(c => c.Status == "not_achieved")} chưa đạt, {r.Clos.Count(c => c.Status is "partial" or "no_data")} thiếu dữ liệu.");
        var gpas = (r.Gpas ?? []).GroupBy(g => g.Period).OrderByDescending(g => g.Key, StringComparer.Ordinal).Take(4).OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var period in gpas)
        {
            var cumulative = period.Where(g => g.Cumulative.Gpa != null).Select(g => g.Cumulative.Gpa!.Value).ToArray();
            if (cumulative.Length == 0) continue;
            Add(results, $"Học kỳ {period.Key}: {period.Select(g => g.StudentId).Distinct().Count()} sinh viên, "
                + $"GPA tích lũy trung bình {Number(Math.Round(cumulative.Average(), 2))}/4.");
        }
        if (r.Issues.Length > 0) Add(results, $"Snapshot ghi nhận {r.Issues.Length} vấn đề dữ liệu cần rà soát (ví dụ: {SelfAssessmentRules.Cut(r.Issues[0].Message, 200)}).");
        return facts;
    }

    // A short reading of a frozen LMS evidence payload, so the AI can cite the evidence itself for its numbers.
    public static string? Digest(string? source, string? payload)
    {
        if (source is null || string.IsNullOrEmpty(payload)) return null;
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            int Count(string name) => root.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.GetArrayLength() : 0;
            IEnumerable<JsonElement> Items(string name) => root.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray() : [];
            string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            decimal? Dec(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;
            var text = source switch
            {
                "plo_catalog" => $"Danh mục {Count("plos")} PLO: {string.Join(", ", Items("plos").Select(p => Text(p, "code")).OfType<string>().Take(30))}.",
                "course_list" => $"{Count("courses")} học phần" + (root.TryGetProperty("totalCredits", out var credits) && credits.ValueKind == JsonValueKind.Number
                    ? $", tổng {credits.GetInt32()} tín chỉ." : "."),
                "clo_plo_matrix" => $"{Count("coursePlo")} liên kết học phần–PLO, {Count("cloPlo")} liên kết CLO–PLO, {Count("closWithoutPlo")} CLO chưa liên kết PLO.",
                "assessment_scheme" => $"Cơ cấu đánh giá của {Count("courses")} học phần; "
                    + $"{Items("courses").Count(c => c.TryGetProperty("unassessedClos", out var u) && u.ValueKind == JsonValueKind.Array && u.GetArrayLength() > 0)} học phần còn CLO chưa được đánh giá.",
                "outcome_snapshot" => "Kết quả PLO: " + string.Join("; ", Items("plos").Take(MaxPlos).Select(p =>
                    $"{Text(p, "code")} {(Dec(p, "achievementRate") is decimal rate ? Number(rate) + "%" : "chưa có dữ liệu")} đạt ({StatusLabel(Text(p, "status"))})")) + ".",
                "gpa_summary" => "GPA tích lũy trung bình theo học kỳ: " + string.Join("; ", Items("periods").Select(p =>
                    $"{Text(p, "period")} {(Dec(p, "meanCumulativeGpa") is decimal g ? Number(g) : "—")} ({(p.TryGetProperty("students", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : 0)} SV)")) + ".",
                _ => null,
            };
            return text is null ? null : SelfAssessmentRules.Cut(text, 1800);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { return null; }
    }

    public static string StatusLabel(string? status) => status switch
    {
        "achieved" => "đạt chỉ tiêu",
        "not_achieved" => "chưa đạt chỉ tiêu",
        "partial" => "thiếu một phần dữ liệu",
        "excluded" => "không tính",
        _ => "chưa có dữ liệu",
    };

    private static string Number(decimal value) => value.ToString("0.##", Vi);

    private static string List(IReadOnlyList<string> codes) => string.Join(", ", codes.Take(15)) + (codes.Count > 15 ? $" và {codes.Count - 15} học phần khác" : "");
}
