using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class SelfAssessmentSectionConfiguration : IEntityTypeConfiguration<SelfAssessmentSection>
{
    public void Configure(EntityTypeBuilder<SelfAssessmentSection> entity)
    {
        entity.HasKey(e => e.Id).HasName("self_assessment_sections_pkey");
        entity.ToTable("self_assessment_sections", "accreditation", t =>
        {
            t.HasCheckConstraint("self_assessment_sections_status_ck", $"status IN ({EvidenceCodes.Sql(SelfAssessmentRules.SectionStatuses.All)})");
            t.HasCheckConstraint("self_assessment_sections_rating_ck",
                "(rating IS NULL OR rating BETWEEN 1 AND 7) AND (suggested_rating IS NULL OR suggested_rating BETWEEN 1 AND 7)");
        });
        entity.HasIndex(e => new { e.ReportId, e.CriterionId }, "self_assessment_sections_uq").IsUnique();

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.ReportId).HasColumnName("report_id");
        entity.Property(e => e.CriterionId).HasColumnName("criterion_id");
        entity.Property(e => e.DisplayOrder).HasColumnName("display_order");
        entity.Property(e => e.Status).HasColumnName("status");
        entity.Property(e => e.Content).HasColumnType("jsonb").HasColumnName("content");
        entity.Property(e => e.Sources).HasColumnType("jsonb").HasColumnName("sources");
        entity.Property(e => e.SuggestedRating).HasColumnName("suggested_rating");
        entity.Property(e => e.Rating).HasColumnName("rating");
        entity.Property(e => e.RatingRationale).HasMaxLength(SelfAssessmentRules.MaxRationale).HasColumnName("rating_rationale");
        entity.Property(e => e.Model).HasMaxLength(120).HasColumnName("model");
        entity.Property(e => e.PromptVersion).HasMaxLength(60).HasColumnName("prompt_version");
        entity.Property(e => e.DroppedRefs).HasColumnName("dropped_refs");
        entity.Property(e => e.Error).HasMaxLength(2000).HasColumnName("error");
        entity.Property(e => e.GeneratedAt).HasColumnName("generated_at");
        entity.Property(e => e.UpdatedBy).HasColumnName("updated_by");
        entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").HasColumnName("updated_at");
        entity.Property(e => e.ApprovedBy).HasColumnName("approved_by");
        entity.Property(e => e.ApprovedAt).HasColumnName("approved_at");
        entity.Property(e => e.Revision).IsConcurrencyToken().HasColumnName("revision");

        entity.HasOne(e => e.Report).WithMany(r => r.Sections)
            .HasForeignKey(e => e.ReportId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("self_assessment_sections_report_id_fkey");
        entity.HasOne<AunCriterion>().WithMany()
            .HasForeignKey(e => e.CriterionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("self_assessment_sections_criterion_id_fkey");
    }
}
