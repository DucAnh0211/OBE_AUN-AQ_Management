using System.Text.Json;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.Modules.Curriculum.Application;
using ObeAunQa.Modules.Curriculum.Domain;

namespace ObeAunQa.Modules.Accreditation.Tests;

public sealed class LmsEvidenceTests
{
    private static readonly DateTime Now = new(2026, 11, 22, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Created = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Every_lms_source_maps_to_existing_aun_requirements()
    {
        var assembly = typeof(LmsSourceCatalog).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith(".Data.AunQaProgramme4.json", StringComparison.Ordinal));
        using var doc = JsonDocument.Parse(assembly.GetManifestResourceStream(name)!);
        var codes = doc.RootElement.GetProperty("AunCriteria").EnumerateArray()
            .SelectMany(c => c.GetProperty("AunRequirements").EnumerateArray()).Select(r => r.GetProperty("Code").GetString()).ToHashSet();
        Assert.Equal(EvidenceCodes.LmsSources.All.Order(), LmsSourceCatalog.All.Select(e => e.Source).Order());
        Assert.All(LmsSourceCatalog.All, e => Assert.All(e.RequirementCodes, c => Assert.Contains(c, codes)));
        Assert.True(LmsSourceCatalog.Find(EvidenceCodes.LmsSources.OutcomeSnapshot)!.NeedsSnapshot);
        Assert.False(LmsSourceCatalog.Find(EvidenceCodes.LmsSources.PloCatalog)!.NeedsSnapshot);
    }

    [Fact]
    public void Payloads_are_deterministic_and_order_independent()
    {
        var a = LmsPayloads.CloPloMatrix(Source());
        var shuffled = Source() with { Plos = Source().Plos.Reverse().ToArray(), CloMappings = Source().CloMappings.Reverse().ToArray() };
        Assert.Equal(a.Sha256, LmsPayloads.CloPloMatrix(shuffled).Sha256);
        Assert.Equal(64, a.Sha256.Length);
        var changed = Source() with { Plos = [.. Source().Plos, new PloResponse(3, 9, "PLO3", "Work in teams", null, "manual")] };
        Assert.NotEqual(a.Sha256, LmsPayloads.CloPloMatrix(changed).Sha256);
        using var doc = JsonDocument.Parse(a.Json);
        Assert.Equal("CS101:CLO2", Assert.Single(doc.RootElement.GetProperty("closWithoutPlo").EnumerateArray()).GetString());
    }

    [Fact]
    public void A_course_without_assessment_scheme_is_reported_not_dropped()
    {
        var schemes = new Dictionary<long, AssessmentScheme>
        {
            [11] = new(11, 2, true, [new AssessmentComponentInput("MID", "Giữa kỳ", 40, 10, "process", new Dictionary<string, decimal> { ["CLO1"] = 100 }),
                new AssessmentComponentInput("FIN", "Cuối kỳ", 60, 10, "final")]),
        };
        using var doc = JsonDocument.Parse(LmsPayloads.AssessmentScheme(Source(), schemes).Json);
        var courses = doc.RootElement.GetProperty("courses").EnumerateArray().ToArray();
        Assert.Equal(2, courses.Length);
        Assert.Equal(100m, courses[0].GetProperty("totalWeight").GetDecimal());
        Assert.Equal(["CLO2"], courses[0].GetProperty("unassessedClos").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(0, courses[1].GetProperty("components").GetArrayLength());
    }

    [Fact]
    public void Outcome_and_gpa_evidence_hold_aggregates_only()
    {
        var snapshot = Snapshot();
        var outcome = LmsPayloads.OutcomeSnapshot(Source(), snapshot).Json;
        var gpa = LmsPayloads.GpaSummary(Source(), snapshot).Json;
        foreach (var json in new[] { outcome, gpa })
        {
            Assert.DoesNotContain("SV0001", json);
            Assert.DoesNotContain("SV0002", json);
            Assert.DoesNotContain("Nguyễn Văn A", json);
            Assert.DoesNotContain("attempts", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("cloStudents", json, StringComparison.OrdinalIgnoreCase);
        }
        using var o = JsonDocument.Parse(outcome);
        var clo = Assert.Single(o.RootElement.GetProperty("clos").EnumerateArray());
        Assert.Equal(("CS101", 2, 1), (clo.GetProperty("courseCode").GetString(), clo.GetProperty("evaluated").GetInt32(), clo.GetProperty("achieved").GetInt32()));
        using var g = JsonDocument.Parse(gpa);
        var period = Assert.Single(g.RootElement.GetProperty("periods").EnumerateArray());
        Assert.Equal((2, 3.00m, 2.50m, 3.50m), (period.GetProperty("students").GetInt32(), period.GetProperty("meanSemesterGpa").GetDecimal(),
            period.GetProperty("minSemesterGpa").GetDecimal(), period.GetProperty("maxSemesterGpa").GetDecimal()));
    }

    [Fact]
    public void Regenerated_lms_data_replaces_the_previous_copy_and_reopens_review()
    {
        var previous = Lms(EvidenceCodes.LmsSources.CourseList, "aa");
        previous.RequirementLinks.Add(new RequirementEvidenceLink { RequirementId = 5, Source = EvidenceCodes.LinkSources.LmsRule, Confirmed = true, ConfirmedBy = 1 });
        previous.ClaimLinks.Add(new ClaimEvidenceLink { ClaimId = 3, Relation = EvidenceCodes.Relations.Matched, Source = EvidenceCodes.LinkSources.Llm, Confirmed = true, ConfirmedBy = 1 });
        var next = Lms(EvidenceCodes.LmsSources.CourseList, "bb");
        Assert.True(EvidenceRules.SameContent(previous, "AA"));
        Assert.False(EvidenceRules.SameContent(previous, "bb"));

        EvidenceRules.Refresh(previous, next, Now);

        Assert.Equal(EvidenceCodes.Statuses.Superseded, previous.Status);
        Assert.Equal((5L, false), (next.RequirementLinks.Single().RequirementId, next.RequirementLinks.Single().Confirmed));
        Assert.Equal((3L, EvidenceCodes.Relations.Matched, false), (next.ClaimLinks.Single().ClaimId, next.ClaimLinks.Single().Relation, next.ClaimLinks.Single().Confirmed));
        Assert.Throws<InvalidOperationException>(() => EvidenceRules.Refresh(previous, Lms(EvidenceCodes.LmsSources.CourseList, "cc"), Now));
        Assert.Throws<InvalidOperationException>(() => EvidenceRules.Refresh(Lms(EvidenceCodes.LmsSources.CourseList, "dd"), Lms(EvidenceCodes.LmsSources.PloCatalog, "ee"), Now));
    }

    private static Evidence Lms(string source, string sha) => new() { AccreditationId = 1, Title = source, Kind = EvidenceCodes.Kinds.LmsData,
        Status = EvidenceCodes.Statuses.Active, LmsSource = source, Payload = "{}", Sha256 = sha, CapturedAt = Created };

    private static CurriculumReportSnapshot Source()
    {
        var program = new ProgramResponse(1, 1, "U", "University", "IT", "Software engineering", false, 1, 9, "2026", Created, Created);
        var version = new ProgramVersionResponse(9, 1, "2026", "finalized", true, null, 2, Created, null, Created, Created);
        var courses = new[]
        {
            new ProgramCourseResponse(11, 9, 101, "CS101", "Nhập môn", 3, "1", 1, "active", null, null, Created, Created),
            new ProgramCourseResponse(12, 9, 102, "CS102", "Cấu trúc dữ liệu", 4, "2", 2, "active", null, null, Created, Created),
        };
        var plos = new[] { new PloResponse(1, 9, "PLO1", "Apply knowledge", "3", "manual"), new PloResponse(2, 9, "PLO2", "Communicate", "2", "manual") };
        var clos = new[] { new CloResponse(21, 11, "CLO1", "Explain", null, "manual", "active"), new CloResponse(22, 11, "CLO2", "Design", null, "manual", "active") };
        var coursePlo = new[] { new CoursePloMappingResponse(31, 9, 11, 1, "PLO1", "X", "I", "manual", null, null) };
        var cloPlo = new[] { new CloPloMappingResponse(21, "CLO1", 31, 1, "PLO1") };
        return new(program, version, courses, plos, clos, coursePlo, cloPlo);
    }

    private static OutcomeSnapshotResponse Snapshot()
    {
        var scope = new OutcomeScope(9);
        var course = new OutcomeCourse(11, 101, "CS101", "Nhập môn", 3, [new OutcomeDefinition(21, "CLO1", "Explain")], [], []);
        var input = new OutcomeInput(1, 1, scope, new OutcomePolicy(), [course], [new OutcomeDefinition(1, "PLO1", "Apply knowledge")], []);
        var clo = new OutcomeAggregate(21, "CLO1", 2, 2, 1, 0, 0, 50m, 100m, 6.2m, "not_met");
        var plo = new OutcomeAggregate(1, "PLO1", 2, 2, 2, 0, 0, 100m, 100m, 7.1m, "met");
        var gpas = new[]
        {
            new OutcomeGpa(1, "SV0001", "2025-2026-HK1", new GpaSummary(2.5m, 3, 3), new GpaSummary(2.5m, 3, 3), "Trong phạm vi đang chọn"),
            new OutcomeGpa(2, "SV0002", "2025-2026-HK1", new GpaSummary(3.5m, 3, 3), new GpaSummary(3.5m, 3, 3), "Trong phạm vi đang chọn"),
        };
        var students = new[] { new StudentOutcome(1, "SV0001", "Nguyễn Văn A", 5, 11, 21, "CLO1", 4m, 5m, "not_achieved", null, [], [7]) };
        return new(Guid.Parse("7f8d5a0e-0000-4000-8000-000000000001"), Created, 1, false,
            new OutcomeResult("obe/1", input, "hash", "official", [], students, [clo], [], [plo], gpas));
    }
}
