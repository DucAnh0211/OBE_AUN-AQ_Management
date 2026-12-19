using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Infrastructure;
using System.IO.Compression;
using System.Text;

namespace ObeAunQa.Modules.Accreditation.Tests;

public sealed class SelfAssessmentTests
{
    private static readonly HashSet<string> Offered = ["E12", "D1"];

    [Fact]
    public void Parse_reads_one_statement_per_line_with_its_markers()
    {
        var statements = SelfAssessmentRules.Parse("- CTĐT có 10 PLO [D1].\r\n\n• Ban hành chính thức [e12, D1] [E12]\nChưa có minh chứng");
        Assert.Equal(3, statements.Count);
        Assert.Equal("CTĐT có 10 PLO .", statements[0].Text);
        Assert.Equal(["D1"], statements[0].Refs);
        Assert.Equal(["E12", "D1"], statements[1].Refs);
        Assert.Empty(statements[2].Refs);
        var again = SelfAssessmentRules.Parse(SelfAssessmentRules.Format(statements));
        Assert.Equal(statements.Select(s => s.Text), again.Select(s => s.Text));
        Assert.Equal(statements.SelectMany(s => s.Refs), again.SelectMany(s => s.Refs));
    }

    [Fact]
    public void Parse_refuses_oversized_parts()
    {
        Assert.Throws<AccreditationValidationException>(() => SelfAssessmentRules.Parse(new string('a', SelfAssessmentRules.MaxText + 1)));
        Assert.Throws<AccreditationValidationException>(() => SelfAssessmentRules.Parse(string.Join("\n", Enumerable.Range(1, 21).Select(i => "Câu " + i))));
        Assert.Throws<AccreditationValidationException>(() => SelfAssessmentRules.ParseLines(string.Join("\n", Enumerable.Range(1, 16).Select(i => "MC " + i))));
        Assert.Equal(["Biên bản"], SelfAssessmentRules.ParseLines("- Biên bản\nBiên bản\n  "));
    }

    [Fact]
    public void Ai_drafts_keep_only_offered_references_and_cap_ungrounded_ratings()
    {
        var result = Result([new("Có 10 PLO", ["d1", "E99"])], [new("Ban hành", ["E12"])], rating: 6);
        var (content, rating, rationale) = SelfAssessmentRules.FromAi(result, Offered);
        Assert.Equal(["D1"], content.Situation[0].Refs);
        Assert.Equal(6, rating);
        Assert.Equal("Tốt", rationale);
        Assert.Equal(0, SelfAssessmentRules.Unsupported(content));

        var (bare, capped, _) = SelfAssessmentRules.FromAi(Result([new("Có quy trình", ["E77"])], [], rating: 6), Offered);
        Assert.Equal(3, capped);
        Assert.Equal(1, SelfAssessmentRules.Unsupported(bare));

        Assert.Throws<AccreditationAiException>(() => SelfAssessmentRules.FromAi(Result([], [], rating: 8), Offered));
        Assert.Throws<AccreditationAiException>(() => SelfAssessmentRules.FromAi(Result([], [], rating: 4) with { Situation = null }, Offered));
    }

    [Fact]
    public void Unknown_references_are_listed_for_the_editor()
    {
        var content = new ReportContent([new("a", ["E12", "E5"])], [], [new("b", ["D9"])], [], []);
        Assert.Equal(["D9", "E5"], SelfAssessmentRules.UnknownRefs(content, Offered));
        Assert.Equal(12, SelfAssessmentRules.EvidenceIdOf("E12"));
        Assert.Null(SelfAssessmentRules.EvidenceIdOf("D12"));
    }

    [Fact]
    public void Approval_needs_content_a_confirmed_rating_and_every_section()
    {
        var content = new ReportContent([new("a", ["E12"])], [], [], [], []);
        Assert.NotNull(SelfAssessmentRules.CanApproveSection("pending", null, 4));
        Assert.NotNull(SelfAssessmentRules.CanApproveSection("generated", content, null));
        Assert.NotNull(SelfAssessmentRules.CanApproveSection("approved", content, 4));
        Assert.Null(SelfAssessmentRules.CanApproveSection("edited", content, 4));
        Assert.NotNull(SelfAssessmentRules.CheckRating(0));
        Assert.Null(SelfAssessmentRules.CheckRating(null));
        Assert.Equal("Còn 1 tiêu chuẩn chưa được duyệt.", SelfAssessmentRules.CanApproveReport(["approved", "edited"]));
        Assert.Null(SelfAssessmentRules.CanApproveReport(["approved", "approved"]));
        Assert.NotNull(SelfAssessmentRules.CanApproveReport([]));
        Assert.Equal(4.33m, SelfAssessmentRules.Average([4, 4, 5, null]));
        Assert.Null(SelfAssessmentRules.Average([null]));
    }

    [Fact]
    public void Lms_payloads_are_digested_for_the_ai()
    {
        Assert.Equal("Danh mục 2 PLO: PLO1, PLO2.", SelfAssessmentFacts.Digest("plo_catalog", """{"plos":[{"code":"PLO1"},{"code":"PLO2"}]}"""));
        Assert.Equal("3 học phần, tổng 120 tín chỉ.", SelfAssessmentFacts.Digest("course_list", """{"courses":[{},{},{}],"totalCredits":120}"""));
        Assert.Contains("PLO1 75% đạt (đạt chỉ tiêu)", SelfAssessmentFacts.Digest("outcome_snapshot", """{"plos":[{"code":"PLO1","achievementRate":75,"status":"achieved"}]}"""));
        Assert.Null(SelfAssessmentFacts.Digest("plo_catalog", "not json"));
        Assert.Null(SelfAssessmentFacts.Digest("unknown", "{}"));
    }

    [Fact]
    public void Exporter_writes_a_word_document_and_a_pdf()
    {
        var exporter = new SelfAssessmentExporter();
        var report = Report();
        var docx = exporter.Docx(report);
        using (var zip = new ZipArchive(new MemoryStream(docx)))
        {
            using var reader = new StreamReader(zip.GetEntry("word/document.xml")!.Open(), Encoding.UTF8);
            var xml = reader.ReadToEnd();
            Assert.Contains("Kết quả học tập mong đợi", xml);
            Assert.Contains("Quyết định ban hành CTĐT", xml);
        }
        var pdf = exporter.Pdf(report);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public void Report_tables_are_per_school_with_one_section_per_criterion()
    {
        using var db = new AccreditationDbContext(new DbContextOptionsBuilder<AccreditationDbContext>().UseNpgsql("Host=localhost;Database=model_only").Options);
        var model = db.GetService<IDesignTimeModel>().Model;
        var reports = model.GetEntityTypes().Single(e => e.GetTableName() == "self_assessment_reports");
        var sections = model.GetEntityTypes().Single(e => e.GetTableName() == "self_assessment_sections");
        Assert.NotNull(reports.FindProperty("SchoolId"));
        Assert.NotEmpty(sections.GetDeclaredQueryFilters());
        Assert.Equal(["ReportId", "CriterionId"], sections.GetIndexes().Single(i => i.GetDatabaseName() == "self_assessment_sections_uq").Properties.Select(p => p.Name));
        Assert.True(sections.FindProperty("Revision")!.IsConcurrencyToken);
        Assert.Contains(model.GetEntityTypes().Single(e => e.GetTableName() == "ai_usage").GetCheckConstraints(), c => c.Sql.Contains("'report'"));
    }

    private static ReportAiResult Result(IReadOnlyList<ReportStatement> situation, IReadOnlyList<ReportStatement> strengths, int rating) =>
        new("gpt", "aun-report/1", situation, strengths, [new("Chưa khảo sát", [])], [new("Khảo sát", [])], ["Biên bản", "Biên bản"],
            rating, "Tốt", 0, null);

    private static SelfAssessmentReportResponse Report()
    {
        var now = new DateTime(2026, 12, 17, 0, 0, 0, DateTimeKind.Utc);
        var content = new ReportContent([new("CTĐT có 10 PLO", ["D1"])], [new("Ban hành chính thức", ["E12"])],
            [new("Chưa khảo sát bên liên quan", [])], [new("Khảo sát định kỳ", [])], ["Biên bản khảo sát"]);
        var section = new SelfAssessmentSectionResponse(1, 1, "1", "Kết quả học tập mong đợi", 1, "approved", content,
            [new ReportSource("E12", "Quyết định ban hành CTĐT", "document", 12)], 0, 5, 5, "Đạt", "gpt", "aun-report/1", 0, null, now, now, now, 2);
        var empty = section with { Id = 2, CriterionId = 2, CriterionCode = "2", CriterionTitle = "Cấu trúc CTĐT", DisplayOrder = 2, Content = null, Rating = null, Sources = [] };
        return new(1, 1, "Báo cáo tự đánh giá", "approved", 1, "7480101", "Khoa học máy tính", "AUN-QA", "4.0", now, 1, now, now, 1, null, 5,
            [new ReportFact("D1", "Chuẩn đầu ra", "CTĐT có 10 PLO.")], [section, empty]);
    }
}
