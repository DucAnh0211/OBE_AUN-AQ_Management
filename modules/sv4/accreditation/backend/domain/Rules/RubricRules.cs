using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ObeAunQa.Modules.Accreditation.Domain.Rules;

// Pure rules of the AI SAR check against the rubric.
public static class RubricRules
{
    public sealed record Counts(int Total, int Addressed, int Partial, int Missing, int Unclear);

    // What counts for the dossier: the reviewer's verdict when there is one, otherwise the AI's.
    public static string Effective(string aiStatus, string? reviewerStatus) => reviewerStatus ?? aiStatus;

    public static Counts Count(IEnumerable<string> effective)
    {
        var all = effective.ToArray();
        int Of(string s) => all.Count(x => x == s);
        return new(all.Length, Of(EvidenceCodes.FindingStatuses.Addressed), Of(EvidenceCodes.FindingStatuses.Partial),
            Of(EvidenceCodes.FindingStatuses.Missing), Of(EvidenceCodes.FindingStatuses.Unclear));
    }

    // Everything the verdict depends on. A change of any part (a re-cut section, an edited checkpoint, another model or
    // prompt) gives another hash, so the requirement is asked again; an unchanged one reuses the stored verdict.
    public static string InputHash(string model, string promptVersion, string rubricVersion, string requirementCode, string statement,
        IEnumerable<(string Code, string Text, IReadOnlyList<string> Questions)> checkpoints, string sectionText)
    {
        var canonical = JsonSerializer.Serialize(new
        {
            model, promptVersion, rubricVersion, requirementCode, statement,
            checkpoints = checkpoints.Select(c => new { c.Code, c.Text, c.Questions }).ToArray(),
            sectionText,
        });
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    // Whitespace- and case-insensitive containment, the same test the AI service applies before it returns a quote. The model
    // sees bullet glyphs as a dash (claims.py), so a quote may carry "-" where the SAR has "●".
    private const string Bullets = "●•▪▫◦■□○◆◇❖➢➤►▶✓✔";

    public static string Normalize(string text)
    {
        var plain = new string(text.Select(ch => Bullets.Contains(ch) ? '-' : ch).ToArray());
        return string.Join(' ', plain.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
    }

    public static bool Contains(string haystack, string quote) =>
        quote.Length > 0 && Normalize(haystack).Contains(Normalize(quote), StringComparison.Ordinal);
}
