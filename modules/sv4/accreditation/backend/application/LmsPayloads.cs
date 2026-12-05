using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ObeAunQa.Modules.Curriculum.Application;

namespace ObeAunQa.Modules.Accreditation.Application;

// Frozen, aggregate-only views of academic data used as layer-3 evidence. Pure functions over Curriculum's public
// read contracts; ordering is fixed so the same source data always yields the same JSON and SHA-256.
// No student identifiers or individual scores are ever copied into evidence.
public static class LmsPayloads
{
    public const string SchemaVersion = "lms-evidence/1";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public sealed record ProgramInfo(long Id, string Code, string Name, long VersionId, string VersionCode, string VersionStatus);
    public sealed record Frozen(string Json, string Sha256);

    public sealed record PloRow(string Code, string Statement, string? LevelCode);
    public sealed record CourseRow(long Id, string? Code, string Name, int Credits, string? Semester, int DisplayOrder, bool CountsTowardGpa);
    public sealed record CoursePloRow(string? CourseCode, string CourseName, string PloCode, string WeightCode, string ProgressionCode);
    public sealed record CloPloRow(string? CourseCode, string CloCode, string PloCode);
    public sealed record ComponentRow(string Code, string Name, string Kind, decimal Weight, decimal MaxScore, IReadOnlyList<CloShare> Clos);
    public sealed record CloShare(string CloCode, decimal Percent);
    public sealed record CourseScheme(string? CourseCode, string CourseName, int Revision, bool Locked, decimal TotalWeight,
        IReadOnlyList<ComponentRow> Components, IReadOnlyList<string> UnassessedClos);
    public sealed record AggregateRow(string? CourseCode, string Code, int Eligible, int Evaluated, int Achieved, int Missing, int Excluded,
        decimal? AchievementRate, decimal? DataCoverageRate, decimal? MeanScore, string Status);
    public sealed record IssueRow(string Code, string Message);
    public sealed record GpaPeriodRow(string Period, int Students, int WithSemesterGpa, decimal? MeanSemesterGpa, decimal? MinSemesterGpa,
        decimal? MaxSemesterGpa, int WithCumulativeGpa, decimal? MeanCumulativeGpa);

    public static ProgramInfo Program(CurriculumReportSnapshot s) =>
        new(s.Program.Id, s.Program.Code, s.Program.Name, s.Version.Id, s.Version.VersionCode, s.Version.Status);

    public static Frozen PloCatalog(CurriculumReportSnapshot s) => Freeze(new
    {
        schema = SchemaVersion, source = "plo_catalog", program = Program(s),
        plos = s.Plos.OrderBy(p => p.Code, StringComparer.Ordinal).Select(p => new PloRow(p.Code, p.Statement, p.LevelCode)).ToArray(),
    });

    public static Frozen CourseList(CurriculumReportSnapshot s) => Freeze(new
    {
        schema = SchemaVersion, source = "course_list", program = Program(s),
        totalCredits = s.Courses.Sum(c => c.Credits),
        courses = Courses(s).Select(c => new CourseRow(c.Id, c.InstitutionalCode, c.Name, c.Credits, c.Semester, c.DisplayOrder, c.CountsTowardGpa)).ToArray(),
    });

    public static Frozen CloPloMatrix(CurriculumReportSnapshot s)
    {
        var courses = s.Courses.ToDictionary(c => c.Id);
        var cloCourse = s.Clos.ToDictionary(c => c.Id, c => courses.GetValueOrDefault(c.ProgramCourseId));
        return Freeze(new
        {
            schema = SchemaVersion, source = "clo_plo_matrix", program = Program(s),
            plos = s.Plos.Select(p => p.Code).Order(StringComparer.Ordinal).ToArray(),
            coursePlo = s.CourseMappings.Where(m => courses.ContainsKey(m.ProgramCourseId))
                .Select(m => (Course: courses[m.ProgramCourseId], m))
                .OrderBy(x => x.Course.DisplayOrder).ThenBy(x => x.Course.Id).ThenBy(x => x.m.PloCode, StringComparer.Ordinal)
                .Select(x => new CoursePloRow(x.Course.InstitutionalCode, x.Course.Name, x.m.PloCode, x.m.WeightCode, x.m.ProgressionCode)).ToArray(),
            cloPlo = s.CloMappings.Select(m => (Course: cloCourse.GetValueOrDefault(m.CloId), m))
                .OrderBy(x => x.Course?.DisplayOrder ?? int.MaxValue).ThenBy(x => x.Course?.Id ?? 0)
                .ThenBy(x => x.m.CloCode, StringComparer.Ordinal).ThenBy(x => x.m.PloCode, StringComparer.Ordinal)
                .Select(x => new CloPloRow(x.Course?.InstitutionalCode, x.m.CloCode, x.m.PloCode)).ToArray(),
            closWithoutPlo = s.Clos.Where(c => s.CloMappings.All(m => m.CloId != c.Id))
                .OrderBy(c => cloCourse[c.Id]?.DisplayOrder ?? int.MaxValue).ThenBy(c => c.Code, StringComparer.Ordinal)
                .Select(c => $"{cloCourse[c.Id]?.InstitutionalCode ?? "?"}:{c.Code}").ToArray(),
        });
    }

    // One entry per course of the version, so a course without a scheme is visible as a gap rather than silently missing.
    public static Frozen AssessmentScheme(CurriculumReportSnapshot s, IReadOnlyDictionary<long, AssessmentScheme> schemes) => Freeze(new
    {
        schema = SchemaVersion, source = "assessment_scheme", program = Program(s),
        courses = Courses(s).Select(c =>
        {
            var scheme = schemes.GetValueOrDefault(c.Id);
            var components = (scheme?.Components ?? []).OrderBy(x => x.Code, StringComparer.Ordinal)
                .Select(x => new ComponentRow(x.Code, x.Name, x.Kind, x.Weight, x.MaxScore,
                    (x.Clos ?? new Dictionary<string, decimal>()).OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => new CloShare(k.Key, k.Value)).ToArray()))
                .ToArray();
            var assessed = components.SelectMany(x => x.Clos.Select(k => k.CloCode)).ToHashSet(StringComparer.Ordinal);
            var unassessed = s.Clos.Where(k => k.ProgramCourseId == c.Id && !assessed.Contains(k.Code)).Select(k => k.Code).Order(StringComparer.Ordinal).ToArray();
            return new CourseScheme(c.InstitutionalCode, c.Name, scheme?.Revision ?? 0, scheme?.Locked ?? false, components.Sum(x => x.Weight), components, unassessed);
        }).ToArray(),
    });

    // Aggregates only. The snapshot's per-student rows and scores stay in Curriculum.
    public static Frozen OutcomeSnapshot(CurriculumReportSnapshot s, OutcomeSnapshotResponse snapshot)
    {
        var r = snapshot.Result;
        var courseOfClo = r.Input.Courses.SelectMany(c => c.Clos.Select(k => (k.Id, c.Code))).ToDictionary(x => x.Id, x => x.Code);
        return Freeze(new
        {
            schema = SchemaVersion, source = "outcome_snapshot", program = Program(s),
            snapshot = new { id = snapshot.Id, createdAt = snapshot.CreatedAt, r.SchemaVersion, r.SourceHash, r.Status, scope = r.Input.Scope, policy = r.Input.Policy },
            clos = r.Clos.Select(a => Row(courseOfClo.GetValueOrDefault(a.OutcomeId), a))
                .OrderBy(a => a.CourseCode, StringComparer.Ordinal).ThenBy(a => a.Code, StringComparer.Ordinal).ToArray(),
            plos = r.Plos.Select(a => Row(null, a)).OrderBy(a => a.Code, StringComparer.Ordinal).ToArray(),
            issues = r.Issues.Select(i => new IssueRow(i.Code, i.Message)).OrderBy(i => i.Code, StringComparer.Ordinal).ThenBy(i => i.Message, StringComparer.Ordinal).ToArray(),
        });
    }

    // Per-period GPA statistics of the snapshot scope; no student codes.
    public static Frozen GpaSummary(CurriculumReportSnapshot s, OutcomeSnapshotResponse snapshot)
    {
        var rows = snapshot.Result.Gpas ?? [];
        return Freeze(new
        {
            schema = SchemaVersion, source = "gpa_summary", program = Program(s),
            snapshot = new { id = snapshot.Id, createdAt = snapshot.CreatedAt, snapshot.Result.SourceHash, scope = snapshot.Result.Input.Scope },
            scopeNote = rows.Select(g => g.ScopeNote).Distinct().Order(StringComparer.Ordinal).ToArray(),
            periods = rows.GroupBy(g => g.Period).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
            {
                var semester = g.Where(x => x.Semester.Gpa != null).Select(x => x.Semester.Gpa!.Value).ToArray();
                var cumulative = g.Where(x => x.Cumulative.Gpa != null).Select(x => x.Cumulative.Gpa!.Value).ToArray();
                return new GpaPeriodRow(g.Key, g.Select(x => x.StudentId).Distinct().Count(), semester.Length, Mean(semester),
                    semester.Length == 0 ? null : semester.Min(), semester.Length == 0 ? null : semester.Max(), cumulative.Length, Mean(cumulative));
            }).ToArray(),
        });
    }

    public static Frozen Freeze(object payload)
    {
        var json = JsonSerializer.Serialize(payload, Json);
        return new(json, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant());
    }

    private static IEnumerable<ProgramCourseResponse> Courses(CurriculumReportSnapshot s) => s.Courses.OrderBy(c => c.DisplayOrder).ThenBy(c => c.Id);

    private static AggregateRow Row(string? course, OutcomeAggregate a) => new(course, a.Code, a.EligibleCount, a.EvaluatedCount, a.AchievedCount,
        a.MissingCount, a.ExcludedCount, a.AchievementRate, a.DataCoverageRate, a.MeanScore, a.Status);

    private static decimal? Mean(decimal[] values) => values.Length == 0 ? null : Math.Round(values.Average(), 2, MidpointRounding.AwayFromZero);
}
