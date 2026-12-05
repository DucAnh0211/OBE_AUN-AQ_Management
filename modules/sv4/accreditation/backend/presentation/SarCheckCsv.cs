using System.Text;
using ObeAunQa.Modules.Accreditation.Application;

namespace ObeAunQa.Modules.Accreditation.Presentation;

// One row per checkpoint of the SAR check: what the AI said, what the reviewer decided, and the quotes. Requirements never
// checked get one row with an empty checkpoint, so the list of what is still missing is complete.
internal static class SarCheckCsv
{
    public static string Write(SarCheckExport export)
    {
        var csv = new StringBuilder();
        Row(csv, "requirement", "check_status", "checkpoint", "checkpoint_text", "ai_status", "reviewer_status", "effective_status",
            "ai_rationale", "reviewer_note", "quotes", "locators");
        foreach (var r in export.Requirements)
        {
            if (r.Findings.Count == 0)
            {
                Row(csv, r.RequirementCode, r.Status ?? "not_checked", "", "", "", "", "", "", "", "", "");
                continue;
            }
            foreach (var f in r.Findings)
                Row(csv, r.RequirementCode, r.Status ?? "", f.Code, f.Text, f.AiStatus, f.ReviewerStatus ?? "", f.EffectiveStatus, f.AiRationale,
                    f.ReviewerNote ?? "", string.Join(" | ", f.Quotes.Select(q => q.Text)), string.Join(" | ", f.Quotes.Select(q => q.Locator ?? "")));
        }
        return csv.ToString();
    }

    private static void Row(StringBuilder csv, params string[] cells) => csv.AppendLine(string.Join(',', cells.Select(Cell)));

    // Quoted always; a leading formula character is neutralised so a spreadsheet never evaluates SAR text.
    private static string Cell(string value)
    {
        var text = value.Length > 0 && "=+-@\t\r".Contains(value[0]) ? "'" + value : value;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
