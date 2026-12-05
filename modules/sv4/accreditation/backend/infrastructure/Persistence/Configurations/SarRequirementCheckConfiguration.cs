using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class SarRequirementCheckConfiguration : IEntityTypeConfiguration<SarRequirementCheck>
{
    public void Configure(EntityTypeBuilder<SarRequirementCheck> entity)
    {
        entity.HasKey(e => e.Id).HasName("sar_requirement_checks_pkey");
        entity.ToTable("sar_requirement_checks", "accreditation", t =>
        {
            t.HasCheckConstraint("sar_requirement_checks_status_ck", $"status IN ({EvidenceCodes.Sql(EvidenceCodes.CheckStatuses.All)})");
            t.HasCheckConstraint("sar_requirement_checks_dropped_ck", "dropped_quotes >= 0");
        });
        entity.HasIndex(e => new { e.SarId, e.RequirementId }, "sar_requirement_checks_uq").IsUnique();

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.SarId).HasColumnName("sar_id");
        entity.Property(e => e.RequirementId).HasColumnName("requirement_id");
        entity.Property(e => e.SectionId).HasColumnName("section_id");
        entity.Property(e => e.Status).HasColumnName("status");
        entity.Property(e => e.Model).HasMaxLength(120).HasColumnName("model");
        entity.Property(e => e.PromptVersion).HasMaxLength(60).HasColumnName("prompt_version");
        entity.Property(e => e.RubricVersion).HasMaxLength(40).HasColumnName("rubric_version");
        entity.Property(e => e.InputSha256).HasMaxLength(64).IsFixedLength().HasColumnName("input_sha256");
        entity.Property(e => e.DroppedQuotes).HasColumnName("dropped_quotes");
        entity.Property(e => e.Error).HasMaxLength(2000).HasColumnName("error");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");
        entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").HasColumnName("updated_at");

        entity.HasOne<SarDocument>().WithMany()
            .HasForeignKey(e => e.SarId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("sar_requirement_checks_sar_id_fkey");
        entity.HasOne<AunRequirement>().WithMany()
            .HasForeignKey(e => e.RequirementId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sar_requirement_checks_requirement_id_fkey");
        // A re-cut removes the sections; the check stays (with its reviewed findings) until the requirement is checked again.
        entity.HasOne<SarSection>().WithMany()
            .HasForeignKey(e => e.SectionId)
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("sar_requirement_checks_section_id_fkey");
    }
}
