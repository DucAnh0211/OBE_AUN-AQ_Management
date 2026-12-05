namespace ObeAunQa.Modules.Accreditation.Domain.Entities;

// Knowledge base index state of one source document (SV4 ingestion; SV5 searches the chunks). Taken over from
// knowledge.ingestion_jobs with the same statuses: uploaded, queued, processing, ready, failed, disabled.
public class KnowledgeJob
{
    public Guid DocumentId { get; set; }

    // document (general knowledge base file), evidence (an evidence document), sar (a SAR cut at its confirmed outline).
    public string SourceKind { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string? Model { get; set; }

    public string? PipelineVersion { get; set; }

    public string? Error { get; set; }

    public string? Warning { get; set; }

    public Guid? Lease { get; set; }

    public DateTime? LeaseUntil { get; set; }

    public bool ForceOcr { get; set; }

    public int Attempts { get; set; }

    public int ChunkCount { get; set; }

    public int Dimensions { get; set; }

    public DateTime UpdatedAt { get; set; }
}
