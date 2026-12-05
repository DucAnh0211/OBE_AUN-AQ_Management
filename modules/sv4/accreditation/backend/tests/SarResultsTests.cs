using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Tests;

public sealed class SarResultsTests
{
    private static readonly SarFrameworkRequirement[] Framework =
    [
        new(1, "1", 1, 11, "1.1", 1, "ELO được xây dựng"),
        new(1, "1", 1, 12, "1.2", 2, "CLO tương thích PLO"),
        new(4, "4", 4, 42, "4.2", 2, "Quy định đánh giá"),
    ];

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private static SarBlockResult Text(string text = "Nội dung") => new("text", text, null, null, null, null, "Trang 3");

    private static SarSectionResult Section(string criterion, string? requirement, int ordinal, string text = "Nội dung", params SarBlockResult[] blocks) =>
        new(criterion, requirement, $"Tiêu chí {requirement ?? criterion}", text, "Trang 3", null, ordinal, 0, 0, blocks.Length > 0 ? blocks : [Text(text)]);

    private static SarCutResult Cut(params SarSectionResult[] sections) => new(sections, null);

    [Fact]
    public void Sections_resolve_framework_ids_and_are_renumbered()
    {
        var sections = SarResults.CheckCut(Cut(Section("4", "4.2", 9), Section("1", null, 2), Section("1", "1.1", 5)), Framework, out var note);
        Assert.Null(note);
        Assert.Equal([(1L, (long?)null, 1), (1L, 11L, 2), (4L, 42L, 3)], sections.Select(s => (s.CriterionId, s.RequirementId, s.Ordinal)));
    }

    [Theory]
    [InlineData("9", null)]      // unknown criterion
    [InlineData("1", "4.2")]     // requirement of another criterion
    [InlineData("1", "1.9")]     // unknown requirement
    public void Sections_outside_the_framework_fail_the_run(string criterion, string? requirement) =>
        Assert.Equal(502, Assert.Throws<AiServiceException>(() => SarResults.CheckCut(Cut(Section(criterion, requirement, 1)), Framework, out _)).StatusCode);

    [Fact]
    public void Duplicate_or_empty_sections_fail_and_long_text_is_cut_with_a_note()
    {
        Assert.Throws<AiServiceException>(() => SarResults.CheckCut(Cut(Section("1", "1.1", 1), Section("1", "1.1", 2)), Framework, out _));
        Assert.Throws<AiServiceException>(() => SarResults.CheckCut(Cut(Section("1", "1.1", 1, "  ")), Framework, out _));
        var cut = SarResults.CheckCut(Cut(Section("1", "1.1", 1, new string('a', SarResults.MaxSectionText + 5))), Framework, out var note);
        Assert.Equal(SarResults.MaxSectionText, cut[0].Text.Length);
        Assert.NotNull(note);
    }

    [Fact]
    public void Tables_and_pictures_are_kept_as_blocks_and_counted()
    {
        var table = new SarBlockResult("table", null, [["Năm", "Tỷ lệ"], ["2025", "90%"]], null, null, "Bảng 1", "Trang 4");
        var picture = new SarBlockResult("image", null, null, Convert.ToBase64String(Png), "image/png", "Hình 1", "Trang 5");
        var section = Assert.Single(SarResults.CheckCut(Cut(Section("1", "1.1", 1, "Nội dung ⟦Bảng 1⟧ ⟦Hình 1⟧", Text(), table, picture)), Framework, out _));
        Assert.Equal((1, 1), (section.FigureCount, section.TableCount));  // counted from the blocks, not trusted from the service
        Assert.Equal([["Năm", "Tỷ lệ"], ["2025", "90%"]], System.Text.Json.JsonSerializer.Deserialize<string[][]>(section.Blocks[1].Rows!));
        Assert.Equal(Png, section.Blocks[2].Image);
        Assert.Equal(((byte[]?)null, (string?)null), (section.Blocks[1].Image, section.Blocks[1].ContentType));  // a DOCX table has cells only
    }

    [Fact]
    public void A_printed_table_keeps_its_picture_and_counts_once_over_two_pages()
    {
        SarBlockResult Table(string label, string type = "image/png") => new("table", null, [["Năm"], ["2025"]], Convert.ToBase64String(Png), type, label, "Trang 4");
        var section = Assert.Single(SarResults.CheckCut(Cut(Section("1", "1.1", 1, "x", Table("Bảng 1"), Table("Bảng 1 (tiếp)"), Table("Bảng 2"))), Framework, out _));
        Assert.Equal((2, 0), (section.TableCount, section.FigureCount));
        Assert.All(section.Blocks, b => Assert.Equal(Png, b.Image));
        Assert.Throws<AiServiceException>(() => SarResults.CheckCut(Cut(Section("1", "1.1", 1, "x", Table("Bảng 1", "image/jpeg"))), Framework, out _));
    }

    [Theory]
    [InlineData("image/svg+xml")]  // not a picture type the page shows
    [InlineData("image/jpeg")]     // PNG bytes under a JPEG type
    public void A_picture_must_carry_its_format_signature(string contentType)
    {
        var picture = new SarBlockResult("image", null, null, Convert.ToBase64String(Png), contentType, "Hình 1", "Trang 5");
        Assert.Throws<AiServiceException>(() => SarResults.CheckCut(Cut(Section("1", "1.1", 1, "x", picture)), Framework, out _));
    }

    [Fact]
    public void Outline_suggestions_resolve_codes_and_reject_foreign_ones()
    {
        SarOutlineNodeResult Node(int ordinal, string kind, string? criterion, string? requirement) =>
            new(ordinal, 2, $"Mục {ordinal}", 12, 100, "Trang 12", new SarOutlineSuggestion(kind, criterion, requirement, 1.7, "lý do"));
        var nodes = SarResults.CheckOutline(new("bookmark", [Node(2, "requirement", "1", "1.2"), Node(1, "criterion", "1", null), Node(3, "none", null, null)], null), Framework);
        (int, string, long?, long?)[] expected = [(1, "criterion", 1, null), (2, "requirement", 1, 12), (3, "none", null, null)];
        Assert.Equal(expected, nodes.Select(n => (n.Ordinal, n.SuggestedKind, n.SuggestedCriterionId, n.SuggestedRequirementId)));
        Assert.All(nodes, n => Assert.Equal(1, n.Confidence));  // clamped to 0–1
        Assert.Throws<AiServiceException>(() => SarResults.CheckOutline(new("bookmark", [Node(1, "requirement", "4", "1.1")], null), Framework));
        Assert.Throws<AiServiceException>(() => SarResults.CheckOutline(new("guessed", [Node(1, "none", null, null)], null), Framework));
    }

    [Fact]
    public void Claims_keep_valid_citations_and_topics_only()
    {
        var result = new SarClaimsResult("model-x", "sar-claims/1", [new SarClaimResult("CTĐT công bố PLO", "CTĐT công bố PLO [H1.01.01.01].",
            ["1.1", "1.1"], [" h1.01.01.01 ", "bad code", "H1.01.01.01"], ["plo_catalog", "grades_raw", "plo_catalog"])]);
        var claim = Assert.Single(SarResults.CheckClaims(result, new HashSet<string> { "1.1", "1.2" }));
        Assert.Equal(["1.1"], claim.RequirementCodes);
        Assert.Equal(["H1.01.01.01"], claim.CitedCodes);
        Assert.Equal(["plo_catalog"], claim.LmsTopics);
    }

    [Fact]
    public void Claims_outside_the_section_requirements_or_without_quote_fail()
    {
        var allowed = new HashSet<string> { "1.1" };
        SarClaimsResult One(string requirement, string quote) => new("m", "p", [new SarClaimResult("Một claim", quote, [requirement], [], [])]);
        Assert.Throws<AiServiceException>(() => SarResults.CheckClaims(One("4.2", "Câu trích"), allowed));
        Assert.Throws<AiServiceException>(() => SarResults.CheckClaims(One("1.1", ""), allowed));
        Assert.Throws<AiServiceException>(() => SarResults.CheckClaims(new SarClaimsResult("", "p", []), allowed));
        Assert.Equal("ctđt công bố plo", SarResults.Normalize("  CTĐT   công bố\nPLO "));
    }
}
