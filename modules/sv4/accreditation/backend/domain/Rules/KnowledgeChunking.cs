using System.Text;
using System.Text.Json;

namespace ObeAunQa.Modules.Accreditation.Domain.Rules;

// Chunks of a SAR for the knowledge base, built from the sections and blocks a person confirmed (no re-parsing):
// paragraphs and table rows are packed up to about Size characters, a chunk never crosses a section (so never two
// requirements), each chunk keeps the page of its first block, the section heading opens the section's first chunk,
// and pictures are left out (no text).
public static class KnowledgeChunking
{
    public const int Size = 1200;

    public sealed record Block(string Kind, string? Text, string? Rows, string? Label, string Locator);
    public sealed record Section(string? RequirementCode, string CriterionCode, string Heading, IReadOnlyList<Block> Blocks);
    public sealed record Chunk(int Ordinal, string Text, string Locator, int StartOffset, string Section, string[] RequirementCodes);

    public static IReadOnlyList<Chunk> ForSar(IEnumerable<Section> sections)
    {
        var chunks = new List<Chunk>();
        foreach (var section in sections)
        {
            var label = section.RequirementCode is { } code ? $"Tiêu chí {code}" : $"Tiêu chuẩn {section.CriterionCode}";
            string[] codes = section.RequirementCode is { } c ? [c] : [];
            var units = new List<(string Text, string Locator)> { (section.Heading.Trim(), section.Blocks.FirstOrDefault()?.Locator ?? "Văn bản") };
            foreach (var block in section.Blocks)
                units.AddRange(Units(block));
            var current = new StringBuilder();
            string? locator = null;
            int start = 0, offset = 0;
            void Flush()
            {
                if (current.Length == 0) return;
                chunks.Add(new(chunks.Count + 1, current.ToString(), Cut(locator!, 100), start, label, codes));
                if (chunks.Count > KnowledgeCodes.MaxChunks) throw new InvalidOperationException("SAR vượt 2.000 chunks.");
                current.Clear();
                locator = null;
            }
            foreach (var (text, at) in units.Where(u => u.Text.Length > 0))
            {
                if (current.Length > 0 && current.Length + 1 + text.Length > Size) Flush();
                if (current.Length == 0) { locator = at; start = offset; }
                else current.Append('\n');
                current.Append(text);
                offset += text.Length + 1;
            }
            Flush();
        }
        return chunks;
    }

    // A paragraph (split at spaces when longer than Size), or a table as "Bảng n" and its rows "| ô | ô |".
    private static IEnumerable<(string, string)> Units(Block block)
    {
        switch (block.Kind)
        {
            case EvidenceCodes.BlockKinds.Text:
                foreach (var piece in Split((block.Text ?? "").Trim())) yield return (piece, block.Locator);
                break;
            case EvidenceCodes.BlockKinds.Table:
                if (!string.IsNullOrWhiteSpace(block.Label)) yield return (block.Label.Trim(), block.Locator);
                foreach (var row in JsonSerializer.Deserialize<string[][]>(block.Rows ?? "[]") ?? [])
                    foreach (var piece in Split("| " + string.Join(" | ", row.Select(cell => cell.Replace('\n', ' ').Trim())) + " |"))
                        yield return (piece, block.Locator);
                break;
        }
    }

    private static IEnumerable<string> Split(string text)
    {
        while (text.Length > Size)
        {
            var cut = text.LastIndexOf(' ', Size);
            if (cut < Size / 2) cut = Size;
            yield return text[..cut].Trim();
            text = text[cut..].Trim();
        }
        if (text.Length > 0) yield return text;
    }

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}
