using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class ClaimEvidenceLinkConfiguration : IEntityTypeConfiguration<ClaimEvidenceLink>
{
    public void Configure(EntityTypeBuilder<ClaimEvidenceLink> entity)
    {
        entity.HasKey(e => new { e.ClaimId, e.EvidenceId }).HasName("claim_evidence_links_pkey");
        entity.ToTable("claim_evidence_links", "accreditation", t =>
        {
            t.HasCheckConstraint("claim_evidence_links_relation_ck", $"relation IN ({EvidenceCodes.Sql(EvidenceCodes.Relations.All)})");
            t.HasCheckConstraint("claim_evidence_links_source_ck", $"source IN ({EvidenceCodes.Sql(EvidenceCodes.LinkSources.ClaimEvidence)})");
            t.HasCheckConstraint("claim_evidence_links_confirmed_ck", "confirmed = (confirmed_by IS NOT NULL)");
        });
        entity.HasIndex(e => e.EvidenceId, "claim_evidence_links_evidence_ix");

        entity.Property(e => e.ClaimId).HasColumnName("claim_id");
        entity.Property(e => e.EvidenceId).HasColumnName("evidence_id");
        entity.Property(e => e.Relation).HasColumnName("relation");
        entity.Property(e => e.Source).HasColumnName("source");
        entity.Property(e => e.Confirmed).HasColumnName("confirmed");
        entity.Property(e => e.ConfirmedBy).HasColumnName("confirmed_by");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");

        entity.HasOne(e => e.Claim).WithMany(c => c.EvidenceLinks)
            .HasForeignKey(e => e.ClaimId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("claim_evidence_links_claim_id_fkey");
        entity.HasOne(e => e.Evidence).WithMany(v => v.ClaimLinks)
            .HasForeignKey(e => e.EvidenceId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("claim_evidence_links_evidence_id_fkey");
    }
}
