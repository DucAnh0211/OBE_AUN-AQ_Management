using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.Modules.Accreditation.Infrastructure;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Tests;

// Knowledge base ingestion taken over from SV5: SAR chunks follow the confirmed sections, the AI output is checked,
// citations carry the dossier's labels.
public sealed class KnowledgeIndexTests
{
    private static KnowledgeChunking.Block Text(string text, string page = "Trang 12") => new("text", text, null, null, page);

    [Fact]
    public void Sar_chunks_never_cross_a_requirement_and_keep_pages()
    {
        var table = new KnowledgeChunking.Block("table", null, JsonSerializer.Serialize(new[] { new[] { "Năm", "Số học phần" }, new[] { "2025", "42" } }),
            "Bảng 1", "Trang 13");
        var picture = new KnowledgeChunking.Block("image", null, null, "Hình 1", "Trang 13");
        var chunks = KnowledgeChunking.ForSar([
            new("1.1", "1", "Tiêu chí 1.1. ELO được xây dựng phù hợp", [Text("CTĐT công bố PLO trên website."), table, picture]),
            new("1.2", "1", "Tiêu chí 1.2. CLO tương thích PLO", [Text("Ma trận CLO–PLO được rà soát.", "Trang 14")]),
            new(null, "4", "Tiêu chuẩn 4. Đánh giá người học", [Text("Giới thiệu tiêu chuẩn 4.", "Trang 20")]),
        ]);
        Assert.Equal([1, 2, 3], chunks.Select(c => c.Ordinal));
        Assert.Equal(["Tiêu chí 1.1", "Tiêu chí 1.2", "Tiêu chuẩn 4"], chunks.Select(c => c.Section));
        Assert.Equal(["1.1"], chunks[0].RequirementCodes);
        Assert.Empty(chunks[2].RequirementCodes);
        Assert.StartsWith("Tiêu chí 1.1. ELO được xây dựng phù hợp\nCTĐT công bố PLO", chunks[0].Text);
        Assert.Contains("Bảng 1\n| Năm | Số học phần |\n| 2025 | 42 |", chunks[0].Text);
        Assert.DoesNotContain("Hình 1", chunks[0].Text); // a picture has no text
        Assert.Equal("Trang 12", chunks[0].Locator);
        Assert.Equal("Trang 14", chunks[1].Locator);
    }

    [Fact]
    public void Long_sar_parts_are_split_at_paragraphs_within_the_limit()
    {
        var paragraphs = Enumerable.Range(1, 30).Select(i => Text($"Đoạn {i}: " + string.Join(' ', Enumerable.Repeat("chuẩn đầu ra", 12)), $"Trang {10 + i / 10}"));
        var long_paragraph = Text(string.Join(' ', Enumerable.Repeat("minh chứng", 400)), "Trang 30");
        var chunks = KnowledgeChunking.ForSar([new("4.2", "4", "Tiêu chí 4.2", [.. paragraphs, long_paragraph])]);
        Assert.True(chunks.Count > 3);
        Assert.All(chunks, c => Assert.InRange(c.Text.Length, 1, KnowledgeChunking.Size));
        Assert.All(chunks, c => Assert.Equal("Tiêu chí 4.2", c.Section));
        Assert.Equal(chunks.Select(c => c.StartOffset).Order(), chunks.Select(c => c.StartOffset)); // offsets grow within the part
        Assert.Equal("Trang 30", chunks[^1].Locator);
    }

    private static KnowledgeIndexResult Result(params KnowledgeChunkResult[] chunks) => new("text-embedding-3-small", "sv4-sar-structure/1", chunks, null);

    [Fact]
    public void Index_results_are_checked_like_external_input()
    {
        var ok = Result(new KnowledgeChunkResult(1, "a", "Trang 1", 0, [0.1f, 0.2f]), new KnowledgeChunkResult(2, "b", "Trang 1", 5, [0.3f, 0.4f]));
        Assert.Equal(2, KnowledgeIndexer.Check(ok, "text-embedding-3-small", 2).Count);
        Assert.Throws<AiServiceException>(() => KnowledgeIndexer.Check(ok, "other-model", 2));
        Assert.Throws<AiServiceException>(() => KnowledgeIndexer.Check(ok, "text-embedding-3-small", 3)); // not the chunks that were sent
        Assert.Throws<AiServiceException>(() => KnowledgeIndexer.Check(Result(new(1, "a", "Trang 1", 0, [0.1f]), new(2, "b", "Trang 1", 0, [0.1f, 0.2f])),
            "text-embedding-3-small", null)); // two dimensions
        Assert.Throws<AiServiceException>(() => KnowledgeIndexer.Check(Result(new KnowledgeChunkResult(2, "a", "Trang 1", 0, [0.1f])), "text-embedding-3-small", null));
        Assert.Throws<AiServiceException>(() => KnowledgeIndexer.Check(Result(new KnowledgeChunkResult(1, "a", "Trang 1", 0, [float.NaN])), "text-embedding-3-small", null));
    }

    [Fact]
    public void Citations_are_labelled_by_kind()
    {
        KnowledgeSource Source(string kind, string? code = null) => new(Guid.NewGuid(), "Quy chế đánh giá 2024", "quy-che.pdf", "application/pdf", false,
            kind, true, 1, 2, code, "Quy chế đánh giá kết quả học tập", ["4.2"], kind == "sar" ? "SAR CTĐT 2026" : null);
        Assert.Equal("Minh chứng H4.04.02.01 · Quy chế đánh giá kết quả học tập", KnowledgeIndexService.Display(Source("evidence", "H4.04.02.01")));
        Assert.Equal("Minh chứng · Quy chế đánh giá kết quả học tập", KnowledgeIndexService.Display(Source("evidence")));
        Assert.Equal("SAR · SAR CTĐT 2026", KnowledgeIndexService.Display(Source("sar")));
        Assert.Equal("Quy chế đánh giá 2024", KnowledgeIndexService.Display(Source("document")));
    }

    [Fact]
    public void Index_tables_are_per_school_and_belong_to_sv4()
    {
        using var db = new AccreditationDbContext(new DbContextOptionsBuilder<AccreditationDbContext>().UseNpgsql("Host=localhost;Database=model_only").Options);
        var model = db.GetService<IDesignTimeModel>().Model;
        IEntityType Table(string name) => model.GetEntityTypes().Single(e => e.GetTableName() == name);
        foreach (var table in new[] { "knowledge_jobs", "knowledge_chunks" })
        {
            Assert.Equal("accreditation", Table(table).GetSchema());
            Assert.NotNull(Table(table).FindProperty("SchoolId"));
            Assert.NotEmpty(Table(table).GetDeclaredQueryFilters());
        }
        Assert.Equal(["DocumentId", "Ordinal"], Table("knowledge_chunks").FindPrimaryKey()!.Properties.Select(p => p.Name));
        Assert.Contains(Table("knowledge_jobs").GetCheckConstraints(), c => c.Name == "knowledge_jobs_status_ck");
    }
}
