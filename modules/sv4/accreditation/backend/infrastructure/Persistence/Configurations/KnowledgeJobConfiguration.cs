using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class KnowledgeJobConfiguration : IEntityTypeConfiguration<KnowledgeJob>
{
    public void Configure(EntityTypeBuilder<KnowledgeJob> entity)
    {
        entity.HasKey(e => e.DocumentId).HasName("knowledge_jobs_pkey");
        entity.ToTable("knowledge_jobs", "accreditation", t =>
        {
            t.HasCheckConstraint("knowledge_jobs_kind_ck", $"source_kind IN ({EvidenceCodes.Sql(KnowledgeCodes.Kinds.All)})");
            t.HasCheckConstraint("knowledge_jobs_status_ck", $"status IN ({EvidenceCodes.Sql(KnowledgeCodes.Statuses.All)})");
            t.HasCheckConstraint("knowledge_jobs_counts_ck", "chunk_count >= 0 AND dimensions >= 0 AND attempts >= 0");
        });
        entity.HasIndex(e => new { e.Status, e.UpdatedAt }, "knowledge_jobs_queue_ix");

        entity.Property(e => e.DocumentId).HasColumnName("document_id");
        entity.Property(e => e.SourceKind).HasMaxLength(20).HasColumnName("source_kind");
        entity.Property(e => e.Status).HasMaxLength(20).HasColumnName("status");
        entity.Property(e => e.Model).HasMaxLength(100).HasColumnName("model");
        entity.Property(e => e.PipelineVersion).HasMaxLength(100).HasColumnName("pipeline_version");
        entity.Property(e => e.Error).HasMaxLength(500).HasColumnName("error");
        entity.Property(e => e.Warning).HasMaxLength(500).HasColumnName("warning");
        entity.Property(e => e.Lease).HasColumnName("lease");
        entity.Property(e => e.LeaseUntil).HasColumnName("lease_until");
        entity.Property(e => e.ForceOcr).HasColumnName("force_ocr");
        entity.Property(e => e.Attempts).HasColumnName("attempts");
        entity.Property(e => e.ChunkCount).HasColumnName("chunk_count");
        entity.Property(e => e.Dimensions).HasColumnName("dimensions");
        entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").HasColumnName("updated_at");

        entity.HasOne<SourceDocument>().WithMany()
            .HasForeignKey(e => e.DocumentId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("knowledge_jobs_document_id_fkey");
    }
}
