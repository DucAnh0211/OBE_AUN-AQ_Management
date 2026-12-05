using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class SarSectionConfiguration : IEntityTypeConfiguration<SarSection>
{
    public void Configure(EntityTypeBuilder<SarSection> entity)
    {
        entity.HasKey(e => e.Id).HasName("sar_sections_pkey");
        entity.ToTable("sar_sections", "accreditation", t =>
        {
            t.HasCheckConstraint("sar_sections_ordinal_ck", "ordinal > 0");
            t.HasCheckConstraint("sar_sections_figure_count_ck", "figure_count >= 0");
            t.HasCheckConstraint("sar_sections_table_count_ck", "table_count >= 0");
            t.HasCheckConstraint("sar_sections_claims_status_ck",
                $"claims_status IS NULL OR claims_status IN ({EvidenceCodes.Sql(EvidenceCodes.SectionClaimStatuses.All)})");
        });
        entity.HasIndex(e => new { e.SarId, e.Ordinal }, "sar_sections_ordinal_uq").IsUnique();
        entity.HasIndex(e => e.CriterionId, "sar_sections_criterion_ix");
        entity.HasIndex(e => e.RequirementId, "sar_sections_requirement_ix");

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.SarId).HasColumnName("sar_id");
        entity.Property(e => e.CriterionId).HasColumnName("criterion_id");
        entity.Property(e => e.RequirementId).HasColumnName("requirement_id");
        entity.Property(e => e.Heading).HasMaxLength(500).HasColumnName("heading");
        entity.Property(e => e.Text).HasColumnName("text");
        entity.Property(e => e.LocatorStart).HasMaxLength(60).HasColumnName("locator_start");
        entity.Property(e => e.LocatorEnd).HasMaxLength(60).HasColumnName("locator_end");
        entity.Property(e => e.Ordinal).HasColumnName("ordinal");
        entity.Property(e => e.FigureCount).HasDefaultValue(0).HasColumnName("figure_count");
        entity.Property(e => e.TableCount).HasDefaultValue(0).HasColumnName("table_count");
        entity.Property(e => e.ClaimsStatus).HasMaxLength(20).HasColumnName("claims_status");
        entity.Property(e => e.ClaimsError).HasMaxLength(2000).HasColumnName("claims_error");

        entity.HasOne(e => e.Sar).WithMany(s => s.Sections)
            .HasForeignKey(e => e.SarId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("sar_sections_sar_id_fkey");
        entity.HasOne<AunCriterion>().WithMany()
            .HasForeignKey(e => e.CriterionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sar_sections_criterion_id_fkey");
        entity.HasOne<AunRequirement>().WithMany()
            .HasForeignKey(e => e.RequirementId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sar_sections_requirement_id_fkey");
    }
}
