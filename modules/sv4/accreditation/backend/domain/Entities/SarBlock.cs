namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// Content of a SAR section in reading order: a paragraph, a table (rows of cells) or an image cut out of the SAR.
public class SarBlock
{
    public long Id { get; set; }

    public long SectionId { get; set; }

    public int Ordinal { get; set; }

    public string Kind { get; set; } = null!;

    public string? Text { get; set; }

    // JSON array of rows, each an array of cell strings.
    public string? Rows { get; set; }

    // The picture of an image block; on a table of a PDF, the table as printed (narrow columns break words in the cells).
    public byte[]? Image { get; set; }

    public string? ContentType { get; set; }

    // "Bảng 3", "Hình 2": numbered across the SAR, and the marker used in the section text.
    public string? Label { get; set; }

    public string Locator { get; set; } = null!;

    public virtual SarSection Section { get; set; } = null!;
}
