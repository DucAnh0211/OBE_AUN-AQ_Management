using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class KnowledgeIndexChunkConfiguration : IEntityTypeConfiguration<KnowledgeIndexChunk>
{
    public void Configure(EntityTypeBuilder<KnowledgeIndexChunk> entity)
    {
        entity.HasKey(e => new { e.DocumentId, e.Ordinal }).HasName("knowledge_chunks_pkey");
        entity.ToTable("knowledge_chunks", "accreditation", t => t.HasCheckConstraint("knowledge_chunks_ordinal_ck", "ordinal > 0 AND start_offset >= 0"));
        entity.HasIndex(e => new { e.DocumentId, e.Locator }, "knowledge_chunks_locator_ix");

        entity.Property(e => e.DocumentId).HasColumnName("document_id");
        entity.Property(e => e.Ordinal).HasColumnName("ordinal");
        entity.Property(e => e.Text).HasMaxLength(2400).HasColumnName("text");
        entity.Property(e => e.Locator).HasMaxLength(100).HasColumnName("locator");
        entity.Property(e => e.StartOffset).HasColumnName("start_offset");
        entity.Property(e => e.Embedding).HasColumnType("real[]").HasColumnName("embedding");
        entity.Property(e => e.Section).HasMaxLength(60).HasColumnName("section");
        entity.Property(e => e.RequirementCodes).HasColumnName("requirement_codes");

        entity.HasOne<KnowledgeJob>().WithMany()
            .HasForeignKey(e => e.DocumentId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("knowledge_chunks_document_id_fkey");
    }
}
