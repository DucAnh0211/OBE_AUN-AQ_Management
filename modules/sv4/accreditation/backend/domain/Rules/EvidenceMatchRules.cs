using System.Globalization;
using System.Text;

namespace ObeAunQa.Modules.Accreditation.Domain.Rules;

// Pre-ranking of evidence already in the store for one requirement, before the AI is asked which of them fit:
// shared words (Vietnamese diacritics folded, short and common words left out) between the evidence's title, type and
// summary and the requirement's statement, checkpoints and the guide's evidence expectations.
public static class EvidenceMatchRules
{
    public sealed record Candidate(long Id, string Title, string? DocType, string? Summary);

    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "cua", "cac", "va", "duoc", "cho", "trong", "voi", "la", "co", "nhung", "mot", "theo", "tai", "den", "tu", "khi", "de", "nay",
        "the", "and", "of", "to", "are", "is", "be", "for", "in", "on", "its", "all", "shown", "programme", "chuong", "trinh",
        "nam", "so", "ve", "nguoi", "hoc", "bao", "gom", "dam",
    };

    public static IReadOnlyList<long> Rank(IEnumerable<Candidate> candidates, IEnumerable<string> requirementTexts, int take)
    {
        var target = Words(string.Join(' ', requirementTexts));
        return candidates
            .Select(c => (c.Id, Score: Words($"{c.Title} {c.DocType?.Replace('_', ' ')} {c.Summary}").Count(target.Contains), c.Title))
            .OrderByDescending(x => x.Score).ThenBy(x => x.Title, StringComparer.Ordinal).ThenBy(x => x.Id)
            .Take(take).Select(x => x.Id).ToArray();
    }

    public static HashSet<string> Words(string text)
    {
        var folded = Fold(text);
        var words = new HashSet<string>(StringComparer.Ordinal);
        var current = new StringBuilder();
        foreach (var ch in folded + " ")
        {
            if (char.IsLetterOrDigit(ch)) { current.Append(ch); continue; }
            if (current.Length >= 3 && !Common.Contains(current.ToString())) words.Add(current.ToString());
            current.Clear();
        }
        return words;
    }

    // "Đề cương" → "de cuong": lower case, no diacritics, đ → d.
    public static string Fold(string text)
    {
        var decomposed = text.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) builder.Append(ch);
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
