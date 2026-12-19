using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Xml.Linq;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using PdfSharp.Fonts;
using ObeAunQa.Modules.Accreditation.Application;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

// The self-assessment report as Word and PDF. The report is laid out once as blocks, then written in either format, so both read the same:
// summary of ratings, one chapter per AUN-QA criterion, then the evidence and system figures every [E…]/[D…] reference points to.
public sealed class SelfAssessmentExporter : ISelfAssessmentExporter
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly object PdfLock = new();

    private abstract record Block;
    private sealed record Heading(string Text, int Level) : Block;
    private sealed record Text(string Value, bool Bold = false, bool Italic = false) : Block;
    private sealed record Bullet(string Value) : Block;
    private sealed record Table(string[] Headers, double[] Widths, IReadOnlyList<string[]> Rows) : Block;

    private static IReadOnlyList<Block> Layout(SelfAssessmentReportResponse r)
    {
        var approved = r.Status == SelfAssessmentRules.ReportStatuses.Approved;
        var blocks = new List<Block>
        {
            new Heading(r.Title, 0),
            new Text($"Chương trình đào tạo: {r.ProgramCode} – {r.ProgramName}"),
            new Text($"Bộ tiêu chuẩn: {r.FrameworkCode} {r.FrameworkVersion}"),
            new Text($"Ngày tạo: {Day(r.CreatedAt)} • Trạng thái: " + (approved ? $"đã phê duyệt ngày {Day(r.ApprovedAt)}" : "bản nháp, chưa phê duyệt")),
            new Text("Nội dung do AI hỗ trợ soạn từ minh chứng trong hồ sơ và số liệu của hệ thống; mỗi tiêu chuẩn được người phụ trách rà soát, "
                + "chấm mức và duyệt. Mã trong ngoặc vuông ([E…] minh chứng, [D…] số liệu hệ thống) tra ở phụ lục cuối báo cáo.", Italic: true),
            new Heading("Tổng hợp kết quả tự đánh giá", 1),
            new Table(["Tiêu chuẩn", "Tên tiêu chuẩn", "Mức tự đánh giá", "Gợi ý của AI", "Trạng thái"], [2.5, 12, 3.5, 3.5, 4],
                r.Sections.Select(s => new[] { s.CriterionCode, s.CriterionTitle, Rating(s.Rating), Rating(s.SuggestedRating), SectionStatus(s.Status) }).ToArray()),
            new Text($"Mức trung bình: {(r.AverageRating is decimal avg ? avg.ToString("0.##", Vi) + "/7" : "chưa đủ mức đã chấm")} (thang AUN-QA 1–7).", Bold: true),
        };
        foreach (var s in r.Sections)
        {
            blocks.Add(new Heading($"Tiêu chuẩn {s.CriterionCode}. {s.CriterionTitle}", 1));
            if (s.Content is null) { blocks.Add(new Text("Chưa có nội dung.", Italic: true)); continue; }
            void Part(string title, IReadOnlyList<ReportStatement> items, bool grounded)
            {
                blocks.Add(new Heading(title, 2));
                if (items.Count == 0) { blocks.Add(new Text("Không có.", Italic: true)); return; }
                foreach (var item in items)
                    blocks.Add(new Bullet(item.Text + string.Concat(item.Refs.Select(x => $" [{x}]")) + (grounded && item.Refs.Count == 0 ? " (chưa có minh chứng)" : "")));
            }
            Part("1. Mô tả hiện trạng", s.Content.Situation, true);
            Part("2. Điểm mạnh", s.Content.Strengths, true);
            Part("3. Điểm tồn tại", s.Content.Weaknesses, false);
            Part("4. Kế hoạch cải tiến", s.Content.Improvements, false);
            blocks.Add(new Heading("5. Minh chứng cần bổ sung", 2));
            if (s.Content.MissingEvidence.Count == 0) blocks.Add(new Text("Không có.", Italic: true));
            foreach (var m in s.Content.MissingEvidence) blocks.Add(new Bullet(m));
            blocks.Add(new Heading("6. Tự đánh giá", 2));
            blocks.Add(new Text($"Mức tự đánh giá: {Rating(s.Rating)} • Gợi ý của AI: {Rating(s.SuggestedRating)}", Bold: true));
            if (s.RatingRationale is { Length: > 0 } why) blocks.Add(new Text(why));
        }
        var evidence = r.Sections.SelectMany(s => s.Sources).GroupBy(s => s.Ref).Select(g => g.First())
            .OrderBy(s => s.EvidenceId ?? long.MaxValue).ToArray();
        blocks.Add(new Heading("Phụ lục 1. Minh chứng được trích dẫn", 1));
        if (evidence.Length == 0) blocks.Add(new Text("Chưa có minh chứng nào được trích dẫn.", Italic: true));
        else blocks.Add(new Table(["Mã", "Minh chứng", "Loại"], [2.5, 19, 4.4],
            evidence.Select(e => new[] { e.Ref, e.Title, Kind(e.Kind) }).ToArray()));
        blocks.Add(new Heading("Phụ lục 2. Số liệu hệ thống", 1));
        if (r.Facts.Count == 0) blocks.Add(new Text("Không có.", Italic: true));
        else blocks.Add(new Table(["Mã", "Nhóm", "Số liệu"], [2.5, 4.4, 19], r.Facts.Select(f => new[] { f.Ref, f.Group, f.Text }).ToArray()));
        return blocks;
    }

    public byte[] Docx(SelfAssessmentReportResponse report)
    {
        var blocks = Layout(report);
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
            XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
            Add(zip, "[Content_Types].xml", new XDocument(new XElement(types + "Types",
                new XElement(types + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                Override(types, "/word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"),
                Override(types, "/word/styles.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"),
                Override(types, "/word/footer.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.footer+xml"))));
            Add(zip, "_rels/.rels", new XDocument(new XElement(rel + "Relationships", Relationship(rel, "rId1", "officeDocument", "word/document.xml"))));
            Add(zip, "word/_rels/document.xml.rels", new XDocument(new XElement(rel + "Relationships",
                Relationship(rel, "styles", "styles", "styles.xml"), Relationship(rel, "footer", "footer", "footer.xml"))));
            Add(zip, "word/styles.xml", new XDocument(new XElement(W + "styles",
                new XElement(W + "docDefaults", new XElement(W + "rPrDefault", new XElement(W + "rPr",
                    new XElement(W + "rFonts", new XAttribute(W + "ascii", "Times New Roman"), new XAttribute(W + "hAnsi", "Times New Roman")),
                    new XElement(W + "sz", new XAttribute(W + "val", "24")), new XElement(W + "lang", new XAttribute(W + "val", "vi-VN"))))))));
            var body = new XElement(W + "body");
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case Heading h: body.Add(Paragraph(h.Text, bold: true, size: h.Level switch { 0 => 36, 1 => 30, _ => 26 }, keepNext: true, center: h.Level == 0)); break;
                    case Text t: body.Add(Paragraph(t.Value, t.Bold, t.Italic)); break;
                    case Bullet b: body.Add(Paragraph("• " + b.Value, indent: true)); break;
                    case Table t: body.Add(WordTable(t)); body.Add(Paragraph("")); break;
                }
            }
            XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            body.Add(new XElement(W + "sectPr",
                new XElement(W + "footerReference", new XAttribute(W + "type", "default"), new XAttribute(r + "id", "footer")),
                new XElement(W + "pgSz", new XAttribute(W + "w", "11906"), new XAttribute(W + "h", "16838")),
                new XElement(W + "pgMar", new XAttribute(W + "top", "1134"), new XAttribute(W + "bottom", "1134"),
                    new XAttribute(W + "left", "1418"), new XAttribute(W + "right", "1134"), new XAttribute(W + "footer", "500"))));
            Add(zip, "word/document.xml", new XDocument(new XElement(W + "document", new XAttribute(XNamespace.Xmlns + "w", W), body)));
            Add(zip, "word/footer.xml", new XDocument(new XElement(W + "ftr", new XElement(W + "p",
                new XElement(W + "r", new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), Footer(report) + " • Trang ")),
                new XElement(W + "fldSimple", new XAttribute(W + "instr", "PAGE"), new XElement(W + "r", new XElement(W + "t", "1")))))));
        }
        return output.ToArray();
    }

    public byte[] Pdf(SelfAssessmentReportResponse report)
    {
        var blocks = Layout(report);
        lock (PdfLock)
        {
            GlobalFontSettings.FontResolver ??= new FontResolver();
            var document = new Document();
            document.Info.Title = report.Title;
            var normal = document.Styles[StyleNames.Normal]!;
            normal.Font.Name = "Noto Sans";
            normal.Font.Size = 10;
            normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);
            var section = document.AddSection();
            section.PageSetup.PageFormat = PageFormat.A4;
            section.PageSetup.TopMargin = section.PageSetup.BottomMargin = Unit.FromCentimeter(2);
            section.PageSetup.LeftMargin = Unit.FromCentimeter(2.5);
            section.PageSetup.RightMargin = Unit.FromCentimeter(2);
            var footer = section.Footers.Primary.AddParagraph(Footer(report) + " • Trang ");
            footer.AddPageField();
            footer.Format.Font.Size = 8;
            footer.Format.Alignment = ParagraphAlignment.Right;
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case Heading h:
                    {
                        var p = section.AddParagraph(h.Text);
                        p.Format.Font.Size = h.Level switch { 0 => 17, 1 => 13, _ => 11 };
                        p.Format.Font.Bold = true;
                        p.Format.KeepWithNext = true;
                        p.Format.SpaceBefore = Unit.FromPoint(h.Level == 2 ? 6 : 12);
                        p.Format.SpaceAfter = Unit.FromPoint(4);
                        if (h.Level == 0) p.Format.Alignment = ParagraphAlignment.Center;
                        break;
                    }
                    case Text t:
                    {
                        var p = section.AddParagraph(t.Value);
                        p.Format.Font.Bold = t.Bold;
                        p.Format.Font.Italic = t.Italic;
                        break;
                    }
                    case Bullet b:
                    {
                        var p = section.AddParagraph("• " + b.Value);
                        p.Format.LeftIndent = Unit.FromCentimeter(0.6);
                        p.Format.FirstLineIndent = Unit.FromCentimeter(-0.35);
                        break;
                    }
                    case Table t:
                    {
                        var table = section.AddTable();
                        table.Borders.Width = 0.3;
                        table.Borders.Color = Colors.Gray;
                        table.TopPadding = table.BottomPadding = Unit.FromPoint(2);
                        var total = t.Widths.Sum();
                        foreach (var width in t.Widths) table.AddColumn(Unit.FromCentimeter(16.4 * width / total));
                        var header = table.AddRow();
                        header.HeadingFormat = true;
                        header.Format.Font.Bold = true;
                        header.Shading.Color = Color.FromRgb(234, 242, 237);
                        for (var i = 0; i < t.Headers.Length; i++) header.Cells[i].AddParagraph(t.Headers[i]);
                        foreach (var cells in t.Rows)
                        {
                            var row = table.AddRow();
                            for (var i = 0; i < cells.Length; i++) row.Cells[i].AddParagraph(cells[i]);
                        }
                        section.AddParagraph();
                        break;
                    }
                }
            }
            var renderer = new PdfDocumentRenderer { Document = document };
            renderer.RenderDocument();
            using var output = new MemoryStream();
            renderer.PdfDocument.Save(output, false);
            return output.ToArray();
        }
    }

    private static string Footer(SelfAssessmentReportResponse r) =>
        r.Status == SelfAssessmentRules.ReportStatuses.Approved ? $"{r.ProgramCode} • Báo cáo tự đánh giá đã phê duyệt" : $"{r.ProgramCode} • Bản nháp chưa phê duyệt";

    private static string Day(DateTime? value) => value is DateTime d ? d.AddHours(7).ToString("dd/MM/yyyy", Vi) : "—";

    private static string Rating(int? value) => value is int v ? $"{v}/7" : "—";

    private static string SectionStatus(string status) => status switch
    {
        "approved" => "Đã duyệt",
        "edited" => "Đã chỉnh sửa",
        "generated" => "AI đã soạn",
        "failed" => "Soạn lỗi",
        _ => "Chưa soạn",
    };

    private static string Kind(string kind) => kind switch { "document" => "Tài liệu", "lms_data" => "Dữ liệu học vụ", _ => kind };

    private static XElement Paragraph(string text, bool bold = false, bool italic = false, int size = 24, bool keepNext = false, bool center = false, bool indent = false) =>
        new(W + "p",
            new XElement(W + "pPr", new XElement(W + "spacing", new XAttribute(W + "after", "80")),
                keepNext ? new XElement(W + "keepNext") : null,
                center ? new XElement(W + "jc", new XAttribute(W + "val", "center")) : null,
                indent ? new XElement(W + "ind", new XAttribute(W + "left", "360"), new XAttribute(W + "hanging", "200")) : null),
            new XElement(W + "r", new XElement(W + "rPr", bold ? new XElement(W + "b") : null, italic ? new XElement(W + "i") : null,
                    new XElement(W + "sz", new XAttribute(W + "val", size))),
                new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));

    private static XElement WordTable(Table t)
    {
        const int total = 9354;
        var widths = t.Widths.Select(w => (int)(total * w / t.Widths.Sum())).ToArray();
        XElement Row(string[] cells, bool header) => new(W + "tr",
            new XElement(W + "trPr", new XElement(W + "cantSplit"), header ? new XElement(W + "tblHeader") : null),
            cells.Select((c, i) => new XElement(W + "tc", new XElement(W + "tcPr",
                new XElement(W + "tcW", new XAttribute(W + "w", widths[i]), new XAttribute(W + "type", "dxa")),
                header ? new XElement(W + "shd", new XAttribute(W + "val", "clear"), new XAttribute(W + "fill", "EAF2ED")) : null),
                Paragraph(c, header, size: 20))));
        return new XElement(W + "tbl",
            new XElement(W + "tblPr", new XElement(W + "tblW", new XAttribute(W + "w", total), new XAttribute(W + "type", "dxa")),
                new XElement(W + "tblLayout", new XAttribute(W + "type", "fixed")),
                new XElement(W + "tblBorders", new[] { "top", "left", "bottom", "right", "insideH", "insideV" }.Select(b =>
                    new XElement(W + b, new XAttribute(W + "val", "single"), new XAttribute(W + "sz", "4"), new XAttribute(W + "color", "9AA5A0"))))),
            new XElement(W + "tblGrid", widths.Select(w => new XElement(W + "gridCol", new XAttribute(W + "w", w)))),
            Row(t.Headers, true), t.Rows.Select(r => Row(r, false)));
    }

    private static XElement Override(XNamespace types, string name, string type) =>
        new(types + "Override", new XAttribute("PartName", name), new XAttribute("ContentType", type));

    private static XElement Relationship(XNamespace rel, string id, string type, string target) =>
        new(rel + "Relationship", new XAttribute("Id", id), new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/" + type),
            new XAttribute("Target", target));

    private static void Add(ZipArchive zip, string path, XDocument document)
    {
        using var stream = zip.CreateEntry(path).Open();
        document.Save(stream);
    }

    // Noto Sans, embedded from the Reporting module's assets (same faces, so either resolver serves both modules).
    private sealed class FontResolver : IFontResolver
    {
        public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
            new(bold ? "NotoSans-Bold.ttf" : "NotoSans-Regular.ttf", false, italic);

        public byte[] GetFont(string faceName)
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith(faceName, StringComparison.Ordinal)))!;
            using var output = new MemoryStream();
            stream.CopyTo(output);
            return output.ToArray();
        }
    }
}
