using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class SarOutlineNodeConfiguration : IEntityTypeConfiguration<SarOutlineNode>
{
    public void Configure(EntityTypeBuilder<SarOutlineNode> entity)
    {
        var kinds = EvidenceCodes.Sql(EvidenceCodes.OutlineKinds.All);
        entity.HasKey(e => e.Id).HasName("sar_outline_nodes_pkey");
        entity.ToTable("sar_outline_nodes", "accreditation", t =>
        {
            t.HasCheckConstraint("sar_outline_nodes_position_ck", "ordinal > 0 AND level BETWEEN 1 AND 9 AND page >= 0 AND (top IS NULL OR top >= 0)");
            t.HasCheckConstraint("sar_outline_nodes_kind_ck", $"kind IS NULL OR kind IN ({kinds})");
            t.HasCheckConstraint("sar_outline_nodes_suggested_kind_ck", $"suggested_kind IN ({kinds})");
            t.HasCheckConstraint("sar_outline_nodes_place_ck", SarOutlineRules.Sql("kind", "criterion_id", "requirement_id"));
            t.HasCheckConstraint("sar_outline_nodes_suggested_place_ck",
                SarOutlineRules.Sql("suggested_kind", "suggested_criterion_id", "suggested_requirement_id"));
            t.HasCheckConstraint("sar_outline_nodes_review_ck", "(kind IS NULL) = (reviewed_at IS NULL)");
            t.HasCheckConstraint("sar_outline_nodes_confidence_ck", "confidence BETWEEN 0 AND 1");
        });
        entity.HasIndex(e => new { e.SarId, e.Ordinal }, "sar_outline_nodes_ordinal_uq").IsUnique();

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.SarId).HasColumnName("sar_id");
        entity.Property(e => e.Ordinal).HasColumnName("ordinal");
        entity.Property(e => e.Level).HasColumnName("level");
        entity.Property(e => e.Title).HasMaxLength(400).HasColumnName("title");
        entity.Property(e => e.Locator).HasMaxLength(60).HasColumnName("locator");
        entity.Property(e => e.Page).HasColumnName("page");
        entity.Property(e => e.Top).HasColumnName("top");
        entity.Property(e => e.SuggestedKind).HasMaxLength(20).HasColumnName("suggested_kind");
        entity.Property(e => e.SuggestedCriterionId).HasColumnName("suggested_criterion_id");
        entity.Property(e => e.SuggestedRequirementId).HasColumnName("suggested_requirement_id");
        entity.Property(e => e.Confidence).HasColumnName("confidence");
        entity.Property(e => e.SuggestionReason).HasMaxLength(300).HasColumnName("suggestion_reason");
        entity.Property(e => e.Kind).HasMaxLength(20).HasColumnName("kind");
        entity.Property(e => e.CriterionId).HasColumnName("criterion_id");
        entity.Property(e => e.RequirementId).HasColumnName("requirement_id");
        entity.Property(e => e.ReviewedBy).HasColumnName("reviewed_by");
        entity.Property(e => e.ReviewedAt).HasColumnName("reviewed_at");

        entity.HasOne(e => e.Sar).WithMany(s => s.Nodes)
            .HasForeignKey(e => e.SarId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("sar_outline_nodes_sar_id_fkey");
        entity.HasOne<AunCriterion>().WithMany().HasForeignKey(e => e.CriterionId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sar_outline_nodes_criterion_id_fkey");
        entity.HasOne<AunRequirement>().WithMany().HasForeignKey(e => e.RequirementId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sar_outline_nodes_requirement_id_fkey");
        entity.HasOne<AunCriterion>().WithMany().HasForeignKey(e => e.SuggestedCriterionId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sar_outline_nodes_suggested_criterion_id_fkey");
        entity.HasOne<AunRequirement>().WithMany().HasForeignKey(e => e.SuggestedRequirementId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sar_outline_nodes_suggested_requirement_id_fkey");
    }
}
