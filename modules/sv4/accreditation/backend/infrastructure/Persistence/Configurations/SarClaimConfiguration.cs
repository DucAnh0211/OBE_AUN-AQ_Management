using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class SarClaimConfiguration : IEntityTypeConfiguration<SarClaim>
{
    public void Configure(EntityTypeBuilder<SarClaim> entity)
    {
        entity.HasKey(e => e.Id).HasName("sar_claims_pkey");
        entity.ToTable("sar_claims", "accreditation", t =>
        {
            t.HasCheckConstraint("sar_claims_status_ck", $"status IN ({EvidenceCodes.Sql(EvidenceCodes.ClaimStatuses.All)})");
            t.HasCheckConstraint("sar_claims_ordinal_ck", "ordinal > 0");
            t.HasCheckConstraint("sar_claims_topics_ck", $"lms_topics <@ ARRAY[{EvidenceCodes.Sql(EvidenceCodes.LmsSources.All)}]::text[]");
        });
        entity.HasIndex(e => new { e.SectionId, e.Ordinal }, "sar_claims_ordinal_uq").IsUnique();
        entity.HasIndex(e => new { e.SarId, e.Status }, "sar_claims_status_ix");

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.SarId).HasColumnName("sar_id");
        entity.Property(e => e.SectionId).HasColumnName("section_id");
        entity.Property(e => e.Ordinal).HasColumnName("ordinal");
        entity.Property(e => e.Text).HasMaxLength(4000).HasColumnName("text");
        entity.Property(e => e.Quote).HasMaxLength(4000).HasDefaultValue("").HasColumnName("quote");
        entity.Property(e => e.CitedCodes).HasColumnName("cited_codes");
        entity.Property(e => e.LmsTopics).HasColumnName("lms_topics");
        entity.Property(e => e.Status).HasColumnName("status");
        entity.Property(e => e.Model).HasMaxLength(120).HasColumnName("model");
        entity.Property(e => e.ReviewedBy).HasColumnName("reviewed_by");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");
        entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").HasColumnName("updated_at");

        entity.HasOne(e => e.Section).WithMany(s => s.Claims)
            .HasForeignKey(e => e.SectionId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("sar_claims_section_id_fkey");
        entity.HasOne<SarDocument>().WithMany()
            .HasForeignKey(e => e.SarId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("sar_claims_sar_id_fkey");
    }
}
