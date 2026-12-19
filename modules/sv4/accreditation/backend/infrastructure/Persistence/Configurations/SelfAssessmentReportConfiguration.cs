using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class SelfAssessmentReportConfiguration : IEntityTypeConfiguration<SelfAssessmentReport>
{
    public void Configure(EntityTypeBuilder<SelfAssessmentReport> entity)
    {
        entity.HasKey(e => e.Id).HasName("self_assessment_reports_pkey");
        entity.ToTable("self_assessment_reports", "accreditation", t =>
            t.HasCheckConstraint("self_assessment_reports_status_ck", $"status IN ({EvidenceCodes.Sql(SelfAssessmentRules.ReportStatuses.All)})"));
        entity.HasIndex(e => e.AccreditationId, "self_assessment_reports_round_ix");

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.AccreditationId).HasColumnName("accreditation_id");
        entity.Property(e => e.VersionId).HasColumnName("version_id");
        entity.Property(e => e.Title).HasMaxLength(SelfAssessmentRules.MaxTitle).HasColumnName("title");
        entity.Property(e => e.Status).HasColumnName("status");
        entity.Property(e => e.Facts).HasColumnType("jsonb").HasColumnName("facts");
        entity.Property(e => e.CreatedBy).HasColumnName("created_by");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");
        entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").HasColumnName("updated_at");
        entity.Property(e => e.ApprovedBy).HasColumnName("approved_by");
        entity.Property(e => e.ApprovedAt).HasColumnName("approved_at");
        entity.Property(e => e.EvidenceId).HasColumnName("evidence_id");

        entity.HasOne<ProgramAccreditation>().WithMany()
            .HasForeignKey(e => e.AccreditationId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("self_assessment_reports_accreditation_id_fkey");
        // The saved copy may be disabled or superseded later; the report keeps pointing at it.
        entity.HasOne<Evidence>().WithMany()
            .HasForeignKey(e => e.EvidenceId)
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("self_assessment_reports_evidence_id_fkey");
    }
}
