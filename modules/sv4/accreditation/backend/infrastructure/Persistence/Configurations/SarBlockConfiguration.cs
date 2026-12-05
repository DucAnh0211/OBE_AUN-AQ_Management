using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class SarBlockConfiguration : IEntityTypeConfiguration<SarBlock>
{
    public void Configure(EntityTypeBuilder<SarBlock> entity)
    {
        entity.HasKey(e => e.Id).HasName("sar_blocks_pkey");
        entity.ToTable("sar_blocks", "accreditation", t =>
        {
            t.HasCheckConstraint("sar_blocks_ordinal_ck", "ordinal > 0");
            t.HasCheckConstraint("sar_blocks_kind_ck",
                $"(kind = '{EvidenceCodes.BlockKinds.Text}' AND text IS NOT NULL AND rows IS NULL AND image IS NULL)"
                + $" OR (kind = '{EvidenceCodes.BlockKinds.Table}' AND rows IS NOT NULL AND label IS NOT NULL AND (image IS NULL) = (content_type IS NULL))"
                + $" OR (kind = '{EvidenceCodes.BlockKinds.Image}' AND image IS NOT NULL AND content_type IS NOT NULL AND rows IS NULL AND label IS NOT NULL)");
        });
        entity.HasIndex(e => new { e.SectionId, e.Ordinal }, "sar_blocks_ordinal_uq").IsUnique();

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.SectionId).HasColumnName("section_id");
        entity.Property(e => e.Ordinal).HasColumnName("ordinal");
        entity.Property(e => e.Kind).HasMaxLength(10).HasColumnName("kind");
        entity.Property(e => e.Text).HasColumnName("text");
        entity.Property(e => e.Rows).HasColumnType("jsonb").HasColumnName("rows");
        entity.Property(e => e.Image).HasColumnName("image");
        entity.Property(e => e.ContentType).HasMaxLength(40).HasColumnName("content_type");
        entity.Property(e => e.Label).HasMaxLength(30).HasColumnName("label");
        entity.Property(e => e.Locator).HasMaxLength(60).HasColumnName("locator");

        entity.HasOne(e => e.Section).WithMany(s => s.Blocks)
            .HasForeignKey(e => e.SectionId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("sar_blocks_section_id_fkey");
    }
}
