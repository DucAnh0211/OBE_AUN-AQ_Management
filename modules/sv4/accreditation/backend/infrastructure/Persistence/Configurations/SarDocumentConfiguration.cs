using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class SarDocumentConfiguration : IEntityTypeConfiguration<SarDocument>
{
    public void Configure(EntityTypeBuilder<SarDocument> entity)
    {
        entity.HasKey(e => e.Id).HasName("sar_documents_pkey");
        entity.ToTable("sar_documents", "accreditation", t =>
        {
            t.HasCheckConstraint("sar_documents_status_ck", $"status IN ({EvidenceCodes.Sql(EvidenceCodes.SarStatuses.All)})");
            t.HasCheckConstraint("sar_documents_attempts_ck", "attempts >= 0");
            t.HasCheckConstraint("sar_documents_outline_source_ck",
                $"outline_source IS NULL OR outline_source IN ({EvidenceCodes.Sql(EvidenceCodes.OutlineSources.All)})");
        });
        entity.HasIndex(e => new { e.AccreditationId, e.DocumentId }, "sar_documents_document_uq").IsUnique();
        entity.HasIndex(e => new { e.Status, e.LeaseUntil }, "sar_documents_queue_ix");

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.AccreditationId).HasColumnName("accreditation_id");
        entity.Property(e => e.DocumentId).HasColumnName("document_id");
        entity.Property(e => e.Status).HasColumnName("status");
        entity.Property(e => e.Model).HasMaxLength(120).HasColumnName("model");
        entity.Property(e => e.PromptVersion).HasMaxLength(60).HasColumnName("prompt_version");
        entity.Property(e => e.Error).HasMaxLength(2000).HasColumnName("error");
        entity.Property(e => e.Warning).HasMaxLength(2000).HasColumnName("warning");
        entity.Property(e => e.OutlineSource).HasMaxLength(20).HasColumnName("outline_source");
        entity.Property(e => e.Lease).HasColumnName("lease");
        entity.Property(e => e.LeaseUntil).HasColumnName("lease_until");
        entity.Property(e => e.Attempts).HasColumnName("attempts");
        entity.Property(e => e.CreatedBy).HasColumnName("created_by");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");
        entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").HasColumnName("updated_at");

        // Deleting a round with a dossier is refused; the repository turns the violation into a conflict.
        entity.HasOne(e => e.Accreditation).WithMany()
            .HasForeignKey(e => e.AccreditationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sar_documents_accreditation_id_fkey");
        entity.HasOne<SourceDocument>().WithMany()
            .HasForeignKey(e => e.DocumentId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sar_documents_document_id_fkey");
    }
}
