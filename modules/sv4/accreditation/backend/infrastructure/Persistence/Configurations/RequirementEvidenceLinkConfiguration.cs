using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class RequirementEvidenceLinkConfiguration : IEntityTypeConfiguration<RequirementEvidenceLink>
{
    public void Configure(EntityTypeBuilder<RequirementEvidenceLink> entity)
    {
        entity.HasKey(e => new { e.RequirementId, e.EvidenceId }).HasName("requirement_evidence_links_pkey");
        entity.ToTable("requirement_evidence_links", "accreditation", t =>
        {
            t.HasCheckConstraint("requirement_evidence_links_source_ck", $"source IN ({EvidenceCodes.Sql(EvidenceCodes.LinkSources.RequirementEvidence)})");
            t.HasCheckConstraint("requirement_evidence_links_confirmed_ck", "confirmed = (confirmed_by IS NOT NULL)");
        });
        entity.HasIndex(e => e.EvidenceId, "requirement_evidence_links_evidence_ix");

        entity.Property(e => e.RequirementId).HasColumnName("requirement_id");
        entity.Property(e => e.EvidenceId).HasColumnName("evidence_id");
        entity.Property(e => e.Source).HasColumnName("source");
        entity.Property(e => e.Confirmed).HasColumnName("confirmed");
        entity.Property(e => e.ConfirmedBy).HasColumnName("confirmed_by");
        entity.Property(e => e.Reason).HasMaxLength(1000).HasColumnName("reason");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");

        entity.HasOne<AunRequirement>().WithMany()
            .HasForeignKey(e => e.RequirementId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("requirement_evidence_links_requirement_id_fkey");
        entity.HasOne(e => e.Evidence).WithMany(v => v.RequirementLinks)
            .HasForeignKey(e => e.EvidenceId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("requirement_evidence_links_evidence_id_fkey");
    }
}
