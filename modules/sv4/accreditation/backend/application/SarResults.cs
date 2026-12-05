using System.Diagnostics.CodeAnalysis;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Application;

// Validation of what the AI service returns. Its output is treated like any external input: codes must exist in the
// framework, sizes must fit the database, and anything malformed fails the run instead of being stored.
public static class SarResults
{
    public const int MaxSections = 400;
    public const int MaxSectionText = 120_000;
    public const int MaxClaims = 40;
    public const int MaxNodes = 600;
    public const int MaxBlocks = 20_000;
    public const int MaxBlockText = 20_000;
    public const int MaxImageBytes = 1_500_000;
    public const int MaxTableRows = 400;
    public const int MaxTableColumns = 30;
    public const int MaxCell = 2_000;
    private static readonly string[] ImageTypes = ["image/png", "image/jpeg", "image/gif", "image/webp"];

    public sealed record Node(int Ordinal, int Level, string Title, string Locator, int Page, double? Top, string SuggestedKind,
        long? SuggestedCriterionId, long? SuggestedRequirementId, double Confidence, string? Reason);
    public sealed record Block(string Kind, string? Text, string? Rows, byte[]? Image, string? ContentType, string? Label, string Locator);
    public sealed record Section(long CriterionId, long? RequirementId, string Heading, string Text, string LocatorStart, string? LocatorEnd, int Ordinal,
        int FigureCount, int TableCount, IReadOnlyList<Block> Blocks);
    public sealed record Claim(string Text, string Quote, IReadOnlyList<string> RequirementCodes, string[] CitedCodes, string[] LmsTopics);

    public static IReadOnlyList<Node> CheckOutline(SarOutlineResult? result, IReadOnlyList<SarFrameworkRequirement> framework)
    {
        if (result?.Nodes is null || result.Nodes.Count > MaxNodes || !EvidenceCodes.OutlineSources.All.Contains(result.Source))
            throw Invalid("mục lục SAR");
        var (criteria, requirements) = Codes(framework);
        var seen = new HashSet<int>();
        var nodes = new List<Node>();
        foreach (var n in result.Nodes.OrderBy(n => n.Ordinal))
        {
            var title = (n.Title ?? "").Trim();
            if (n.Ordinal < 1 || !seen.Add(n.Ordinal) || title.Length == 0 || n.Page < 0 || n.Top is < 0 or double.NaN || n.Suggestion is null)
                throw Invalid("mục lục SAR");
            var (criterionId, requirementId) = Place(n.Suggestion.Kind, n.Suggestion.CriterionCode, n.Suggestion.RequirementCode, criteria, requirements);
            var locator = string.IsNullOrWhiteSpace(n.Locator) ? (n.Page > 0 ? $"Trang {n.Page}" : "Văn bản") : n.Locator.Trim();
            nodes.Add(new(n.Ordinal, Math.Clamp(n.Level, 1, 9), Cut(title, 400), Cut(locator, 60), n.Page, n.Top, n.Suggestion.Kind,
                criterionId, requirementId, Math.Round(Math.Clamp(double.IsFinite(n.Suggestion.Confidence) ? n.Suggestion.Confidence : 0, 0, 1), 2),
                Cut(n.Suggestion.Reason?.Trim(), 300)));
        }
        return nodes;
    }

    public static IReadOnlyList<Section> CheckCut(SarCutResult? result, IReadOnlyList<SarFrameworkRequirement> framework, out string? note)
    {
        note = null;
        if (result?.Sections is null || result.Sections.Count > MaxSections) throw Invalid("số phần SAR");
        var (criteria, requirements) = Codes(framework);
        var seen = new HashSet<(long, long?)>();
        var sections = new List<Section>();
        var blocks = 0;
        foreach (var s in result.Sections.OrderBy(s => s.Ordinal))
        {
            var kind = s.RequirementCode is null ? EvidenceCodes.OutlineKinds.Criterion : EvidenceCodes.OutlineKinds.Requirement;
            var (criterionId, requirementId) = Place(kind, s.CriterionCode, s.RequirementCode, criteria, requirements);
            if (!seen.Add((criterionId!.Value, requirementId))) throw Invalid("phần SAR trùng tiêu chí");
            var heading = (s.Heading ?? "").Trim();
            var text = (s.Text ?? "").Trim();
            if (heading.Length == 0 || text.Length == 0 || string.IsNullOrWhiteSpace(s.LocatorStart) || s.Blocks is not { Count: > 0 })
                throw Invalid("nội dung phần SAR");
            blocks += s.Blocks.Count;
            if (blocks > MaxBlocks) throw Invalid("số khối nội dung SAR");
            if (text.Length > MaxSectionText)
            {
                text = text[..MaxSectionText];
                note = $"Một số phần SAR dài hơn {MaxSectionText:N0} ký tự đã được cắt bớt khi tách claim.";
            }
            var checkedBlocks = s.Blocks.Select(CheckBlock).ToArray();
            sections.Add(new(criterionId.Value, requirementId, Cut(heading, 500), text, Cut(s.LocatorStart.Trim(), 60),
                string.IsNullOrWhiteSpace(s.LocatorEnd) ? null : Cut(s.LocatorEnd.Trim(), 60), sections.Count + 1,
                checkedBlocks.Count(b => b.Kind == EvidenceCodes.BlockKinds.Image),
                // A table broken by a page keeps one label ("Bảng 3", "Bảng 3 (tiếp)") and counts once.
                checkedBlocks.Where(b => b.Kind == EvidenceCodes.BlockKinds.Table).Select(b => b.Label!.Replace(" (tiếp)", "")).Distinct(StringComparer.Ordinal).Count(),
                checkedBlocks));
        }
        return sections;
    }

    private static Block CheckBlock(SarBlockResult b)
    {
        var locator = string.IsNullOrWhiteSpace(b.Locator) ? "Văn bản" : Cut(b.Locator.Trim(), 60);
        switch (b.Kind)
        {
            case EvidenceCodes.BlockKinds.Text:
                var text = (b.Text ?? "").Trim();
                if (text.Length == 0) throw Invalid("khối chữ của SAR");
                return new(b.Kind, Cut(text, MaxBlockText), null, null, null, null, locator);
            case EvidenceCodes.BlockKinds.Table:
                if (b.Rows is not { Count: > 0 and <= MaxTableRows } || b.Rows.Any(r => r is null || r.Count > MaxTableColumns) || string.IsNullOrWhiteSpace(b.Label))
                    throw Invalid("bảng của SAR");
                var rows = b.Rows.Select(r => r.Select(c => Cut((c ?? "").Trim(), MaxCell)).ToArray()).ToArray();
                // A table of a PDF comes with its picture; one of a DOCX has cells only.
                var printed = b.Image is null ? null : Picture(b);
                return new(b.Kind, null, System.Text.Json.JsonSerializer.Serialize(rows), printed, printed is null ? null : b.ContentType, Cut(b.Label.Trim(), 30), locator);
            case EvidenceCodes.BlockKinds.Image:
                if (string.IsNullOrWhiteSpace(b.Label)) throw Invalid("hình của SAR");
                return new(b.Kind, null, null, Picture(b), b.ContentType, Cut(b.Label.Trim(), 30), locator);
            default:
                throw Invalid("khối nội dung SAR");
        }
    }

    private static byte[] Picture(SarBlockResult b)
    {
        // Base64 of at most MaxImageBytes; the bytes must carry the signature of the type they are served under.
        if (b.ContentType is null || !ImageTypes.Contains(b.ContentType) || b.Image is not { Length: > 0 } text || text.Length > MaxImageBytes / 3 * 4 + 4)
            throw Invalid("hình của SAR");
        var bytes = new byte[text.Length / 4 * 3 + 3];
        if (!Convert.TryFromBase64String(text, bytes, out var length) || length is 0 or > MaxImageBytes) throw Invalid("hình của SAR");
        var content = bytes[..length];
        if (!(b.ContentType == "image/gif" ? content.AsSpan().StartsWith("GIF8"u8) : SourceFileTypes.HasSignature(b.ContentType, content))) throw Invalid("hình của SAR");
        return content;
    }

    // Resolves a place by codes; anything not in the round's framework fails the run.
    private static (long? CriterionId, long? RequirementId) Place(string? kind, string? criterionCode, string? requirementCode,
        IReadOnlyDictionary<string, long> criteria, IReadOnlyDictionary<string, SarFrameworkRequirement> requirements)
    {
        switch (kind)
        {
            case EvidenceCodes.OutlineKinds.Requirement:
                if (requirementCode is null || !requirements.TryGetValue(requirementCode, out var r) || criterionCode is null
                    || !criteria.TryGetValue(criterionCode, out var c) || r.CriterionId != c) throw Invalid("mã tiêu chí");
                return (c, r.RequirementId);
            case EvidenceCodes.OutlineKinds.Criterion:
                if (criterionCode is null || !criteria.TryGetValue(criterionCode, out var only) || requirementCode is not null) throw Invalid("mã tiêu chuẩn");
                return (only, null);
            case EvidenceCodes.OutlineKinds.Merge or EvidenceCodes.OutlineKinds.None:
                return (null, null);
            default:
                throw Invalid("loại ghép mục lục");
        }
    }

    private static (IReadOnlyDictionary<string, long>, IReadOnlyDictionary<string, SarFrameworkRequirement>) Codes(IReadOnlyList<SarFrameworkRequirement> framework) =>
        (framework.GroupBy(r => r.CriterionCode).ToDictionary(g => g.Key, g => g.First().CriterionId), framework.ToDictionary(r => r.RequirementCode));

    public static IReadOnlyList<Claim> CheckClaims(SarClaimsResult? result, IReadOnlySet<string> allowedRequirementCodes)
    {
        if (result is null || string.IsNullOrWhiteSpace(result.Model) || result.Model.Length > 120
            || string.IsNullOrWhiteSpace(result.PromptVersion) || result.PromptVersion.Length > 60
            || result.Claims is null || result.Claims.Count > MaxClaims)
            throw Invalid("kết quả tách claim");
        var claims = new List<Claim>();
        foreach (var c in result.Claims)
        {
            var text = (c.Text ?? "").Trim();
            var quote = (c.Quote ?? "").Trim();
            if (text.Length is 0 or > 1000 || quote.Length is 0 or > 1000) throw Invalid("nội dung claim");
            var requirements = (c.RequirementCodes ?? []).Distinct(StringComparer.Ordinal).ToArray();
            if (requirements.Length == 0 || requirements.Any(r => !allowedRequirementCodes.Contains(r))) throw Invalid("tiêu chí của claim");
            // A malformed citation is dropped rather than failing the whole section.
            var cited = (c.CitedCodes ?? []).Select(x => EvidenceRules.TryNormalizeCode(x, out var code) ? code : null)
                .OfType<string>().Distinct(StringComparer.Ordinal).Take(20).ToArray();
            var topics = (c.LmsTopics ?? []).Where(EvidenceCodes.LmsSources.All.Contains).Distinct(StringComparer.Ordinal).ToArray();
            claims.Add(new(text, quote, requirements, cited, topics));
        }
        return claims;
    }

    public sealed record Finding(string Code, string Status, string Rationale, IReadOnlyList<string> Quotes);

    // The rubric verdict of one requirement: exactly the checkpoints that were sent, a known status each, and every quote
    // present in the section text (checked again here, so a quote never reaches the database unverified).
    public static IReadOnlyList<Finding> CheckRubric(SarRubricResult? result, IReadOnlyList<string> checkpointCodes, string sectionText)
    {
        if (result is null || string.IsNullOrWhiteSpace(result.Model) || result.Model.Length > 120
            || string.IsNullOrWhiteSpace(result.PromptVersion) || result.PromptVersion.Length > 60 || result.Findings is null
            || result.Dropped < 0 || result.Findings.Count != checkpointCodes.Count
            || !result.Findings.Select(f => f.Code).Order(StringComparer.Ordinal).SequenceEqual(checkpointCodes.Order(StringComparer.Ordinal)))
            throw Invalid("kết quả chấm SAR theo rubric");
        var findings = new List<Finding>();
        foreach (var f in result.Findings)
        {
            if (!EvidenceCodes.FindingStatuses.Ai.Contains(f.Status)) throw Invalid("trạng thái ý kiểm tra");
            var quotes = (f.Quotes ?? []).Select(q => (q ?? "").Trim()).Where(q => q.Length is > 0 and <= 600)
                .Where(q => RubricRules.Contains(sectionText, q)).Distinct(StringComparer.Ordinal).Take(3).ToArray();
            var status = f.Status;
            // A positive verdict whose quotes did not survive is a person's call, as in the AI service.
            if (status is EvidenceCodes.FindingStatuses.Addressed or EvidenceCodes.FindingStatuses.Partial && quotes.Length == 0)
                status = EvidenceCodes.FindingStatuses.Unclear;
            findings.Add(new(f.Code, status, Cut((f.Rationale ?? "").Trim(), 1000), status == EvidenceCodes.FindingStatuses.Missing ? [] : quotes));
        }
        return findings;
    }

    public sealed record EvidenceAnalysis(string Model, string PromptVersion, string Summary, string DocType,
        IReadOnlyList<(string Code, string Reason)> Requirements);

    public static EvidenceAnalysis CheckEvidenceAnalysis(EvidenceAnalysisResult? result, IReadOnlySet<string> allowedRequirementCodes)
    {
        if (result is null || string.IsNullOrWhiteSpace(result.Model) || result.Model.Length > 120
            || string.IsNullOrWhiteSpace(result.PromptVersion) || result.PromptVersion.Length > 60
            || string.IsNullOrWhiteSpace(result.Summary) || !EvidenceCodes.DocTypes.All.Contains(result.DocType) || result.Requirements is null)
            throw Invalid("kết quả phân tích minh chứng");
        var requirements = result.Requirements
            .Where(r => r.Code != null && allowedRequirementCodes.Contains(r.Code) && !string.IsNullOrWhiteSpace(r.Reason))
            .DistinctBy(r => r.Code).Take(5)
            .Select(r => (r.Code, Cut($"{r.Reason.Trim()} — “{Cut((r.Quote ?? "").Trim(), 400)}”", 1000))).ToArray();
        return new(result.Model, result.PromptVersion, Cut(result.Summary.Trim(), 1000), result.DocType, requirements);
    }

    public static AiUsage Usage(AiUsage? usage) =>
        usage is null ? new(0, 0, 0) : new(Math.Clamp(usage.InputTokens, 0, 10_000_000), Math.Clamp(usage.OutputTokens, 0, 10_000_000), Math.Clamp(usage.Calls, 0, 1000));

    public static string Normalize(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    [return: NotNullIfNotNull(nameof(value))]
    public static string? Cut(string? value, int max) => value is null ? null : value.Length <= max ? value : value[..max];

    private static AiServiceException Invalid(string what) => new(502, $"AI service trả {what} không hợp lệ.");
}
