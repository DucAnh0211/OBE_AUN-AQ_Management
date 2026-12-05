using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class SarCheckpointFindingConfiguration : IEntityTypeConfiguration<SarCheckpointFinding>
{
    public void Configure(EntityTypeBuilder<SarCheckpointFinding> entity)
    {
        entity.HasKey(e => e.Id).HasName("sar_checkpoint_findings_pkey");
        entity.ToTable("sar_checkpoint_findings", "accreditation", t =>
        {
            t.HasCheckConstraint("sar_checkpoint_findings_ai_ck", $"ai_status IN ({EvidenceCodes.Sql(EvidenceCodes.FindingStatuses.Ai)})");
            t.HasCheckConstraint("sar_checkpoint_findings_reviewer_ck",
                $"reviewer_status IS NULL OR reviewer_status IN ({EvidenceCodes.Sql(EvidenceCodes.FindingStatuses.Reviewer)})");
            t.HasCheckConstraint("sar_checkpoint_findings_review_ck", "(reviewer_status IS NULL) = (reviewed_by IS NULL)");
        });
        entity.HasIndex(e => new { e.CheckId, e.CheckpointId }, "sar_checkpoint_findings_uq").IsUnique();

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.CheckId).HasColumnName("check_id");
        entity.Property(e => e.CheckpointId).HasColumnName("checkpoint_id");
        entity.Property(e => e.AiStatus).HasColumnName("ai_status");
        entity.Property(e => e.AiRationale).HasMaxLength(1000).HasColumnName("ai_rationale");
        entity.Property(e => e.Quotes).HasColumnType("jsonb").HasColumnName("quotes");
        entity.Property(e => e.ReviewerStatus).HasColumnName("reviewer_status");
        entity.Property(e => e.ReviewerNote).HasMaxLength(1000).HasColumnName("reviewer_note");
        entity.Property(e => e.ReviewedBy).HasColumnName("reviewed_by");
        entity.Property(e => e.ReviewedAt).HasColumnName("reviewed_at");
        entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").HasColumnName("updated_at");

        entity.HasOne(e => e.Check).WithMany(c => c.Findings)
            .HasForeignKey(e => e.CheckId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("sar_checkpoint_findings_check_id_fkey");
        entity.HasOne<AunRequirementCheckpoint>().WithMany()
            .HasForeignKey(e => e.CheckpointId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sar_checkpoint_findings_checkpoint_id_fkey");
    }
}
