using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class AunRequirementCheckpointConfiguration : IEntityTypeConfiguration<AunRequirementCheckpoint>
{
    public void Configure(EntityTypeBuilder<AunRequirementCheckpoint> entity)
    {
        entity.HasKey(e => e.Id).HasName("aun_requirement_checkpoints_pkey");
        entity.ToTable("aun_requirement_checkpoints", "accreditation", t =>
        {
            t.HasCheckConstraint("aun_requirement_checkpoints_ordinal_ck", "ordinal > 0");
            t.HasCheckConstraint("aun_requirement_checkpoints_page_ck", "question_page IS NULL OR question_page > 0");
        });
        entity.HasIndex(e => new { e.RequirementId, e.Code }, "aun_requirement_checkpoints_code_uq").IsUnique();
        entity.HasIndex(e => new { e.RequirementId, e.Ordinal }, "aun_requirement_checkpoints_ordinal_uq").IsUnique();

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.RequirementId).HasColumnName("requirement_id");
        entity.Property(e => e.Code).HasMaxLength(20).HasColumnName("code");
        entity.Property(e => e.Ordinal).HasColumnName("ordinal");
        entity.Property(e => e.Text).HasMaxLength(600).HasColumnName("text");
        entity.Property(e => e.TextEn).HasMaxLength(600).HasColumnName("text_en");
        entity.Property(e => e.Questions).HasColumnName("questions");
        entity.Property(e => e.QuestionPage).HasColumnName("question_page");
        entity.Property(e => e.RubricVersion).HasMaxLength(40).HasColumnName("rubric_version");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");

        entity.HasOne(e => e.Requirement).WithMany()
            .HasForeignKey(e => e.RequirementId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("aun_requirement_checkpoints_requirement_id_fkey");
    }
}
