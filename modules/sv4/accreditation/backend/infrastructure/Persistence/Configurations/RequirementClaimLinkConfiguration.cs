using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class RequirementClaimLinkConfiguration : IEntityTypeConfiguration<RequirementClaimLink>
{
    public void Configure(EntityTypeBuilder<RequirementClaimLink> entity)
    {
        entity.HasKey(e => new { e.RequirementId, e.ClaimId }).HasName("requirement_claim_links_pkey");
        entity.ToTable("requirement_claim_links", "accreditation", t =>
            t.HasCheckConstraint("requirement_claim_links_source_ck", $"source IN ({EvidenceCodes.Sql(EvidenceCodes.LinkSources.RequirementClaim)})"));
        entity.HasIndex(e => e.ClaimId, "requirement_claim_links_claim_ix");

        entity.Property(e => e.RequirementId).HasColumnName("requirement_id");
        entity.Property(e => e.ClaimId).HasColumnName("claim_id");
        entity.Property(e => e.Source).HasColumnName("source");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");

        entity.HasOne<AunRequirement>().WithMany()
            .HasForeignKey(e => e.RequirementId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("requirement_claim_links_requirement_id_fkey");
        entity.HasOne(e => e.Claim).WithMany(c => c.RequirementLinks)
            .HasForeignKey(e => e.ClaimId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("requirement_claim_links_claim_id_fkey");
    }
}
