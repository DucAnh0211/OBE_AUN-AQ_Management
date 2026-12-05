using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.Modules.Accreditation.Infrastructure;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Tests;

// The SV4 AI Evidence Assistant and SAR check against the rubric: everything the AI returns is checked again before storing.
public sealed class AiAssistantTests
{
    private const string Section = "CTĐT công bố 10 PLO trên website khoa [H1.01.01.01]. PLO được xây dựng theo thang Bloom.\n"
        + "● Hằng năm khoa phổ biến chuẩn đầu ra cho sinh viên khóa mới.";

    private static SarRubricResult Rubric(params SarRubricFindingResult[] findings) => new("gpt-test", "sar-rubric/1", findings, 1);

    [Fact]
    public void Rubric_quotes_are_checked_again_and_unsupported_yes_becomes_unclear()
    {
        var findings = SarResults.CheckRubric(Rubric(
                new("1.1.a", "addressed", "Có thang Bloom.", ["PLO được xây dựng theo thang Bloom.", "Một câu không có trong SAR."]),
                new("1.1.b", "partial", "Chung chung.", ["CTĐT tương thích sứ mạng."]),
                new("1.1.c", "addressed", "Phổ biến hằng năm.", ["- hằng năm khoa phổ biến chuẩn đầu ra cho sinh viên khóa mới."])),
            ["1.1.a", "1.1.b", "1.1.c"], Section);
        Assert.Equal(["PLO được xây dựng theo thang Bloom."], findings[0].Quotes);
        Assert.Equal("unclear", findings[1].Status);   // its only quote is not in the SAR
        Assert.Empty(findings[1].Quotes);
        Assert.Equal("addressed", findings[2].Status); // the model saw the bullet as a dash
    }

    [Fact]
    public void Rubric_result_must_answer_exactly_the_checkpoints_sent()
    {
        Assert.Throws<AiServiceException>(() => SarResults.CheckRubric(Rubric(new SarRubricFindingResult("1.1.a", "addressed", "x", [])), ["1.1.a", "1.1.b"], Section));
        Assert.Throws<AiServiceException>(() => SarResults.CheckRubric(Rubric(new SarRubricFindingResult("1.1.a", "maybe", "x", [])), ["1.1.a"], Section));
        Assert.Throws<AiServiceException>(() => SarResults.CheckRubric(Rubric(new SarRubricFindingResult("9.9.z", "missing", "x", [])), ["1.1.a"], Section));
        var missing = SarResults.CheckRubric(Rubric(new SarRubricFindingResult("1.1.a", "missing", "Không nói tới.", ["PLO được xây dựng theo thang Bloom."])), ["1.1.a"], Section);
        Assert.Empty(missing[0].Quotes); // a "missing" verdict carries no supporting quote
    }

    [Fact]
    public void Input_hash_changes_with_every_part_of_the_input()
    {
        (string, string, IReadOnlyList<string>)[] checkpoints = [("1.1.a", "ELO theo thang đo", ["How are the expected learning outcomes formulated?"])];
        var hash = RubricRules.InputHash("m", "sar-rubric/1", "aun4-rubric/1", "1.1", "s", checkpoints, Section);
        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, RubricRules.InputHash("m", "sar-rubric/1", "aun4-rubric/1", "1.1", "s", checkpoints, Section));
        Assert.NotEqual(hash, RubricRules.InputHash("m2", "sar-rubric/1", "aun4-rubric/1", "1.1", "s", checkpoints, Section));
        Assert.NotEqual(hash, RubricRules.InputHash("m", "sar-rubric/2", "aun4-rubric/1", "1.1", "s", checkpoints, Section));
        Assert.NotEqual(hash, RubricRules.InputHash("m", "sar-rubric/1", "aun4-rubric/1", "1.1", "s", checkpoints, Section + "."));
        Assert.NotEqual(hash, RubricRules.InputHash("m", "sar-rubric/1", "aun4-rubric/1", "1.1", "s", [("1.1.a", "ELO khác", [])], Section));
    }

    [Fact]
    public void Effective_verdict_prefers_the_reviewer()
    {
        Assert.Equal("missing", RubricRules.Effective("addressed", "missing"));
        Assert.Equal("unclear", RubricRules.Effective("unclear", null));
        var counts = RubricRules.Count(["addressed", "partial", "missing", "unclear", "addressed"]);
        Assert.Equal(new RubricRules.Counts(5, 2, 1, 1, 1), counts);
    }

    [Fact]
    public void Quotes_are_located_in_their_block_including_table_rows()
    {
        var blocks = new[]
        {
            new SarBlock { Id = 7, Kind = "text", Text = "CTĐT công bố 10 PLO trên website khoa [H1.01.01.01].", Locator = "Trang 12" },
            new SarBlock { Id = 8, Kind = "table", Rows = JsonSerializer.Serialize(new[] { new[] { "PLO", "Bloom" }, new[] { "PLO1", "Áp dụng" } }), Label = "Bảng 1", Locator = "Trang 13" },
        };
        Assert.Equal(new RubricQuote("công bố 10 PLO trên website khoa", 7, "Trang 12"), SarProcessor.Locate("công bố 10 PLO trên website khoa", blocks, "Trang 10"));
        Assert.Equal(8, SarProcessor.Locate("| PLO1 | Áp dụng |", blocks, "Trang 10").BlockId);
        Assert.Equal(new RubricQuote("không có ở đâu", null, "Trang 10"), SarProcessor.Locate("không có ở đâu", blocks, "Trang 10"));
    }

    [Fact]
    public void Gap_report_counts_checkpoints_by_the_effective_verdict()
    {
        GapCriterion[] criteria = [new(1, "1", 1, "ELO")];
        SarFrameworkRequirement[] requirements = [new(1, "1", 1, 11, "1.1", 1, "ELO"), new(1, "1", 1, 12, "1.2", 2, "CLO")];
        GapRubricRow[] rubric = [new(11, "done", 3, ["addressed", "partial", "unclear"], 1), new(12, "no_section", 2, ["missing", "missing"], 0)];
        var (summary, report) = GapAnalysis.Build(criteria, requirements, [], [], [], rubric);
        var first = report[0].Requirements[0];
        Assert.Equal(new GapRubricSummary(3, 1, 1, 0, 1, 1, "done"), first.Rubric);
        Assert.Equal("empty", first.Status); // the gap status stays a matter of claims and evidence
        Assert.Equal(2, summary.RubricChecked);
        Assert.Equal(5, summary.CheckpointsTotal);
        Assert.Equal(1, summary.CheckpointsAddressed);
        Assert.Null(GapAnalysis.Build(criteria, requirements, [], [], []).Criteria[0].Requirements[0].Rubric);
    }

    [Fact]
    public void Evidence_analysis_keeps_known_requirements_and_types_only()
    {
        var allowed = new HashSet<string>(["4.2", "4.3"], StringComparer.Ordinal);
        var result = SarResults.CheckEvidenceAnalysis(new EvidenceAnalysisResult("gpt-test", "evidence-analysis/1", "Quy chế đánh giá năm 2024.",
            "decision_regulation", [new("4.2", "Quy định phúc khảo.", "được phúc khảo"), new("4.2", "Trùng.", "x"), new("9.1", "Lạ.", "y")],
            false, 120, 0, null), allowed);
        Assert.Equal(["4.2"], result.Requirements.Select(r => r.Code));
        Assert.Contains("được phúc khảo", result.Requirements[0].Reason);
        Assert.Throws<AiServiceException>(() => SarResults.CheckEvidenceAnalysis(new EvidenceAnalysisResult("gpt-test", "evidence-analysis/1", "Tóm tắt.",
            "invoice", [], false, 1, 0, null), allowed));
    }

    [Fact]
    public void Matches_must_be_offered_candidates()
    {
        var candidates = new Dictionary<long, SuggestionCandidate> { [7] = new(7, "Quy chế đánh giá 2024", "document", "decision_regulation", null) };
        var result = GapService.Check(new SuggestionResult("gpt-test", "evidence-suggestions/2", [],
                [new(7, "tên do AI ghi", "Quy chế nêu phúc khảo."), new(99, "Không có", "Bịa."), new(7, "x", "Trùng.")], new(10, 5, 1)),
            new HashSet<string>(), candidates);
        Assert.Equal([new EvidenceMatch(7, "Quy chế đánh giá 2024", "Quy chế nêu phúc khảo.")], result.Matches);
        Assert.Null(result.Usage);
    }

    [Fact]
    public void Store_evidence_is_pre_ranked_by_shared_words_without_diacritics()
    {
        var ranked = EvidenceMatchRules.Rank([
                new(1, "Ảnh phòng thí nghiệm", "other", null),
                new(2, "Quy chế đánh giá kết quả học tập", "decision_regulation", "Quy định phúc khảo bài thi"),
                new(3, "Biên bản họp khoa", "meeting_minutes", "Rà soát chương trình")],
            ["Các chính sách về đánh giá kết quả học tập, phúc khảo được phát biểu rõ ràng", "Examination regulations"], 2);
        Assert.Equal([2L, 3L], ranked);
        Assert.Equal("de cuong hoc phan", EvidenceMatchRules.Fold("Đề cương học phần"));
    }

    [Fact]
    public void Rubric_seed_covers_every_requirement_of_aun_qa_4()
    {
        var assembly = typeof(AccreditationSeeder).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith(".Data.AunQaProgramme4Rubric.json")))!;
        using var seed = JsonDocument.Parse(stream);
        var requirements = seed.RootElement.GetProperty("Requirements").EnumerateArray().ToArray();
        Assert.Equal(53, requirements.Length);
        Assert.Equal(53, requirements.Select(r => r.GetProperty("Code").GetString()).Distinct().Count());
        Assert.All(requirements, r => Assert.InRange(r.GetProperty("Checkpoints").GetArrayLength(), 1, 12));
        Assert.Equal("aun4-rubric/1", seed.RootElement.GetProperty("RubricVersion").GetString());
    }

    [Fact]
    public void Rubric_and_usage_tables_follow_tenancy()
    {
        using var db = new AccreditationDbContext(new DbContextOptionsBuilder<AccreditationDbContext>().UseNpgsql("Host=localhost;Database=model_only").Options);
        var model = db.GetService<IDesignTimeModel>().Model;
        IEntityType Table(string name) => model.GetEntityTypes().Single(e => e.GetTableName() == name);
        Assert.Null(Table("aun_requirement_checkpoints").FindProperty("SchoolId")); // shared like the framework
        foreach (var table in new[] { "sar_requirement_checks", "sar_checkpoint_findings", "ai_usage" })
        {
            Assert.NotNull(Table(table).FindProperty("SchoolId"));
            Assert.NotEmpty(Table(table).GetDeclaredQueryFilters());
        }
        Assert.Contains(Table("sar_checkpoint_findings").GetCheckConstraints(), c => c.Name == "sar_checkpoint_findings_reviewer_ck");
        Assert.Equal(DeleteBehavior.SetNull, Table("sar_requirement_checks").GetForeignKeys().Single(f => f.Properties.Single().Name == "SectionId").DeleteBehavior);
    }
}
