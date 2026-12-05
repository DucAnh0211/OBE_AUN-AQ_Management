using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class AiUsageRecordConfiguration : IEntityTypeConfiguration<AiUsageRecord>
{
    public void Configure(EntityTypeBuilder<AiUsageRecord> entity)
    {
        entity.HasKey(e => e.Id).HasName("ai_usage_pkey");
        entity.ToTable("ai_usage", "accreditation", t =>
        {
            t.HasCheckConstraint("ai_usage_operation_ck", $"operation IN ({EvidenceCodes.Sql(EvidenceCodes.AiOperations.All)})");
            t.HasCheckConstraint("ai_usage_counts_ck", "input_tokens >= 0 AND output_tokens >= 0 AND calls >= 0 AND duration_ms >= 0");
        });
        entity.HasIndex(e => new { e.AccreditationId, e.Operation }, "ai_usage_round_ix");
        entity.HasIndex(e => e.SarId, "ai_usage_sar_ix");

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.AccreditationId).HasColumnName("accreditation_id");
        entity.Property(e => e.SarId).HasColumnName("sar_id");
        entity.Property(e => e.EvidenceId).HasColumnName("evidence_id");
        entity.Property(e => e.RequirementId).HasColumnName("requirement_id");
        entity.Property(e => e.Operation).HasColumnName("operation");
        entity.Property(e => e.Model).HasMaxLength(120).HasColumnName("model");
        entity.Property(e => e.PromptVersion).HasMaxLength(60).HasColumnName("prompt_version");
        entity.Property(e => e.InputTokens).HasColumnName("input_tokens");
        entity.Property(e => e.OutputTokens).HasColumnName("output_tokens");
        entity.Property(e => e.Calls).HasColumnName("calls");
        entity.Property(e => e.DurationMs).HasColumnName("duration_ms");
        entity.Property(e => e.CreatedBy).HasColumnName("created_by");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");

        // Usage outlives what it was spent on (a deleted SAR, a re-cut): the references are informational, no foreign keys
        // except the round, which gives the row its school.
        entity.HasOne<ProgramAccreditation>().WithMany()
            .HasForeignKey(e => e.AccreditationId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("ai_usage_accreditation_id_fkey");
    }
}
