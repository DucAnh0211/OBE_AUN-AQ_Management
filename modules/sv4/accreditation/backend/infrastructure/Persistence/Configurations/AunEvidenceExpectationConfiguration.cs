using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class AunEvidenceExpectationConfiguration : IEntityTypeConfiguration<AunEvidenceExpectation>
{
    public void Configure(EntityTypeBuilder<AunEvidenceExpectation> entity)
    {
        entity.HasKey(e => e.Id).HasName("aun_evidence_expectations_pkey");
        entity.ToTable("aun_evidence_expectations", "accreditation", t =>
        {
            t.HasCheckConstraint("aun_evidence_expectations_kind_ck", $"kind IN ({EvidenceCodes.Sql(EvidenceCodes.ExpectationKinds.All)})");
            t.HasCheckConstraint("aun_evidence_expectations_lms_ck",
                $"(kind = 'lms_data') = (lms_source IS NOT NULL) AND (lms_source IS NULL OR lms_source IN ({EvidenceCodes.Sql(EvidenceCodes.LmsSources.All)}))");
            t.HasCheckConstraint("aun_evidence_expectations_page_ck", "source_page IS NULL OR source_page > 0");
        });
        entity.HasIndex(e => new { e.CriterionId, e.Title }, "aun_evidence_expectations_title_uq").IsUnique();
        entity.HasIndex(e => new { e.CriterionId, e.DisplayOrder }, "aun_evidence_expectations_order_uq").IsUnique();

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.CriterionId).HasColumnName("criterion_id");
        entity.Property(e => e.Title).HasMaxLength(300).HasColumnName("title");
        entity.Property(e => e.Kind).HasColumnName("kind");
        entity.Property(e => e.LmsSource).HasColumnName("lms_source");
        entity.Property(e => e.SourcePage).HasColumnName("source_page");
        entity.Property(e => e.DisplayOrder).HasColumnName("display_order");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");

        entity.HasOne(e => e.Criterion).WithMany()
            .HasForeignKey(e => e.CriterionId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("aun_evidence_expectations_criterion_id_fkey");
    }
}
