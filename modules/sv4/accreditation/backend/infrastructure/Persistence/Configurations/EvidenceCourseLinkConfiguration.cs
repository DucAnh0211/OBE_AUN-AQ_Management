using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class EvidenceCourseLinkConfiguration : IEntityTypeConfiguration<EvidenceCourseLink>
{
    public void Configure(EntityTypeBuilder<EvidenceCourseLink> entity)
    {
        entity.HasKey(e => new { e.EvidenceId, e.ProgramCourseId }).HasName("evidence_course_links_pkey");
        entity.ToTable("evidence_course_links", "accreditation");
        entity.HasIndex(e => e.ProgramCourseId, "evidence_course_links_course_ix");

        entity.Property(e => e.EvidenceId).HasColumnName("evidence_id");
        entity.Property(e => e.ProgramCourseId).HasColumnName("program_course_id");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");

        entity.HasOne(e => e.Evidence).WithMany(v => v.CourseLinks)
            .HasForeignKey(e => e.EvidenceId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("evidence_course_links_evidence_id_fkey");
    }
}
