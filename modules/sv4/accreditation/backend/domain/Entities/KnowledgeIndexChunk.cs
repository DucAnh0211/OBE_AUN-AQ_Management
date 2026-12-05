namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// One chunk of the knowledge base index with its embedding. Section and RequirementCodes are set for a SAR
// (chunks never cross a requirement); an evidence document takes its requirements from its confirmed links at read time.
public class KnowledgeIndexChunk
{
    public Guid DocumentId { get; set; }

    public int Ordinal { get; set; }

    public string Text { get; set; } = null!;

    public string Locator { get; set; } = null!;

    public int StartOffset { get; set; }

    public float[] Embedding { get; set; } = [];

    public string? Section { get; set; }

    public string[] RequirementCodes { get; set; } = [];
}
