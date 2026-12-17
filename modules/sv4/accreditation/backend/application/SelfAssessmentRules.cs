using System.Text.Json;
using System.Text.RegularExpressions;

namespace ObeAunQa.Modules.Accreditation.Application;

// Rules of the AI self-assessment report: statuses, the reference format of statements ([E12], [D3]), the checks on what the
// AI returns and on what a person writes, and when a section or the whole report may be approved.
public static partial class SelfAssessmentRules
{
    public const int MaxStatements = 20;
    public const int MaxText = 1200;
    public const int MaxMissing = 15;
    public const int MaxTitle = 200;
    public const int MaxRationale = 1000;

    public static class ReportStatuses
    {
        public const string Draft = "draft";
        public const string Approved = "approved";
        public static readonly string[] All = [Draft, Approved];
    }

    public static class SectionStatuses
    {
        public const string Pending = "pending";
        public const string Generated = "generated";
        public const string Failed = "failed";
        public const string Edited = "edited";
        public const string Approved = "approved";
        public static readonly string[] All = [Pending, Generated, Failed, Edited, Approved];
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string EvidenceRef(long evidenceId) => "E" + evidenceId;

    public static long? EvidenceIdOf(string reference) =>
        reference.Length > 1 && reference[0] == 'E' && long.TryParse(reference[1..], out var id) && id > 0 ? id : null;

    public static bool IsRef(string reference) => RefPattern().IsMatch(reference);

    // One statement per line; "- " or "• " bullets are dropped; [E12] / [D3] markers become references.
    public static IReadOnlyList<ReportStatement> Parse(string? text)
    {
        var statements = new List<ReportStatement>();
        foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
        {
            var refs = MarkerPattern().Matches(raw).SelectMany(m => m.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                .Select(r => r.ToUpperInvariant()).Where(IsRef).Distinct(StringComparer.Ordinal).ToArray();
            var line = Clean(MarkerPattern().Replace(raw, " ")).TrimStart('-', '•', '*', '+', ' ');
            if (line.Length == 0) continue;
            if (line.Length > MaxText) throw Invalid("Mỗi nhận định tối đa 1.200 ký tự.");
            statements.Add(new(line, refs));
        }
        if (statements.Count > MaxStatements) throw Invalid("Mỗi phần tối đa 20 nhận định.");
        return statements;
    }

    // The editable form: the inverse of Parse.
    public static string Format(IEnumerable<ReportStatement> statements) =>
        string.Join("\n", statements.Select(s => s.Text + string.Concat(s.Refs.Select(r => $" [{r}]"))));

    public static IReadOnlyList<string> ParseLines(string? text)
    {
        var lines = (text ?? "").Replace("\r", "").Split('\n').Select(l => Clean(l).TrimStart('-', '•', '*', '+', ' ')).Where(l => l.Length > 0)
            .Distinct(StringComparer.Ordinal).ToArray();
        if (lines.Length > MaxMissing || lines.Any(l => l.Length > 300)) throw Invalid("Tối đa 15 minh chứng cần bổ sung, mỗi dòng tối đa 300 ký tự.");
        return lines;
    }

    // References of a content that are neither offered nor known: what a person must fix before saving.
    public static IReadOnlyList<string> UnknownRefs(ReportContent content, IReadOnlySet<string> known) =>
        All(content).SelectMany(s => s.Refs).Where(r => !known.Contains(r)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    // Statements of fact (situation, strengths) without any reference: shown as needing evidence.
    public static int Unsupported(ReportContent? content) =>
        content is null ? 0 : content.Situation.Concat(content.Strengths).Count(s => s.Refs.Count == 0);

    // What the AI service returns is checked again here: only offered references, bounded text, a rating on the AUN-QA scale.
    public static (ReportContent Content, int Rating, string? Rationale) FromAi(ReportAiResult result, IReadOnlySet<string> offered)
    {
        if (string.IsNullOrWhiteSpace(result.Model) || result.Situation is null || result.Strengths is null || result.Weaknesses is null
            || result.Improvements is null || result.MissingEvidence is null || result.Rating is < 1 or > 7)
            throw new AccreditationAiException(502, "Dịch vụ AI trả bản nháp báo cáo không hợp lệ.");
        IReadOnlyList<ReportStatement> Keep(IReadOnlyList<ReportStatement> items) => items
            .Where(s => s is not null && !string.IsNullOrWhiteSpace(s.Text))
            .Select(s => new ReportStatement(Cut(Clean(s.Text), MaxText), (s.Refs ?? []).Select(r => r.Trim().ToUpperInvariant())
                .Where(offered.Contains).Distinct(StringComparer.Ordinal).ToArray()))
            .Take(MaxStatements).ToArray();
        var content = new ReportContent(Keep(result.Situation), Keep(result.Strengths), Keep(result.Weaknesses), Keep(result.Improvements),
            result.MissingEvidence.Select(m => Cut(Clean(m ?? ""), 300)).Where(m => m.Length > 0).Distinct(StringComparer.Ordinal).Take(MaxMissing).ToArray());
        var rating = result.Rating;
        // The same floor as the AI service: no grounded statement, no rating above 3.
        if (content.Situation.Concat(content.Strengths).All(s => s.Refs.Count == 0)) rating = Math.Min(rating, 3);
        var rationale = string.IsNullOrWhiteSpace(result.RatingRationale) ? null : Cut(Clean(result.RatingRationale), MaxRationale);
        return (content, rating, rationale);
    }

    public static string? CheckRating(int? rating) =>
        rating is null or (>= 1 and <= 7) ? null : "Mức tự đánh giá theo thang AUN-QA từ 1 đến 7.";

    // A section is approved once it has text and a rating a person confirmed.
    public static string? CanApproveSection(string status, ReportContent? content, int? rating)
    {
        if (status == SectionStatuses.Approved) return "Tiêu chuẩn này đã được duyệt.";
        if (content is null) return "Tiêu chuẩn chưa có nội dung: hãy để AI soạn hoặc tự nhập trước khi duyệt.";
        if (rating is null) return "Chọn mức tự đánh giá (1–7) trước khi duyệt.";
        return null;
    }

    public static string? CanApproveReport(IEnumerable<string> sectionStatuses)
    {
        var statuses = sectionStatuses.ToArray();
        if (statuses.Length == 0) return "Báo cáo chưa có tiêu chuẩn nào.";
        var waiting = statuses.Count(s => s != SectionStatuses.Approved);
        return waiting == 0 ? null : $"Còn {waiting} tiêu chuẩn chưa được duyệt.";
    }

    public static decimal? Average(IEnumerable<int?> ratings)
    {
        var values = ratings.OfType<int>().ToArray();
        return values.Length == 0 ? null : Math.Round((decimal)values.Average(), 2, MidpointRounding.AwayFromZero);
    }

    public static ReportContent? ReadContent(string? json) => json is null ? null : JsonSerializer.Deserialize<ReportContent>(json, Json);

    public static IReadOnlyList<T> ReadList<T>(string? json) => string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<T[]>(json, Json) ?? [];

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Json);

    public static IEnumerable<ReportStatement> All(ReportContent content) =>
        content.Situation.Concat(content.Strengths).Concat(content.Weaknesses).Concat(content.Improvements);

    public static string Clean(string text) => WhitespacePattern().Replace(text, " ").Trim();

    public static string Cut(string text, int max) => text.Length <= max ? text : text[..max];

    private static AccreditationValidationException Invalid(string message) =>
        new("Nội dung báo cáo không hợp lệ.", new Dictionary<string, string[]> { ["content"] = [message] });

    [GeneratedRegex(@"^[ED][1-9]\d{0,8}$")]
    private static partial Regex RefPattern();

    [GeneratedRegex(@"\[((?:\s*[EDed]\d+\s*,?)+)\]")]
    private static partial Regex MarkerPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
