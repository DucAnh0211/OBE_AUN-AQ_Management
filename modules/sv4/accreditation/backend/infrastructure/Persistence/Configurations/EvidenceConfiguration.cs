using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class EvidenceConfiguration : IEntityTypeConfiguration<Evidence>
{
    public void Configure(EntityTypeBuilder<Evidence> entity)
    {
        entity.HasKey(e => e.Id).HasName("evidences_pkey");
        entity.ToTable("evidences", "accreditation", t =>
        {
            t.HasCheckConstraint("evidences_kind_ck", $"kind IN ({EvidenceCodes.Sql(EvidenceCodes.Kinds.All)})");
            t.HasCheckConstraint("evidences_status_ck", $"status IN ({EvidenceCodes.Sql(EvidenceCodes.Statuses.All)})");
            t.HasCheckConstraint("evidences_lms_source_ck", $"lms_source IS NULL OR lms_source IN ({EvidenceCodes.Sql(EvidenceCodes.LmsSources.All)})");
            // Each kind uses its own columns only.
            t.HasCheckConstraint("evidences_document_ck",
                "kind <> 'document' OR (document_id IS NOT NULL AND lms_source IS NULL AND payload IS NULL AND excerpt_text IS NULL AND origin_claim_id IS NULL)");
            t.HasCheckConstraint("evidences_lms_ck",
                "kind <> 'lms_data' OR (lms_source IS NOT NULL AND payload IS NOT NULL AND sha256 IS NOT NULL AND captured_at IS NOT NULL AND document_id IS NULL AND excerpt_text IS NULL AND origin_claim_id IS NULL)");
            t.HasCheckConstraint("evidences_excerpt_ck",
                "kind <> 'sar_excerpt' OR (excerpt_text IS NOT NULL AND document_id IS NULL AND lms_source IS NULL AND payload IS NULL)");
            t.HasCheckConstraint("evidences_temporary_ck", "status <> 'temporary' OR kind = 'sar_excerpt'");
            t.HasCheckConstraint("evidences_superseded_ck", "superseded_by_id IS NULL OR (status = 'superseded' AND superseded_by_id <> id)");
            t.HasCheckConstraint("evidences_doc_type_ck", $"doc_type IS NULL OR doc_type IN ({EvidenceCodes.Sql(EvidenceCodes.DocTypes.All)})");
            t.HasCheckConstraint("evidences_ai_doc_type_ck", $"ai_doc_type IS NULL OR ai_doc_type IN ({EvidenceCodes.Sql(EvidenceCodes.DocTypes.All)})");
            t.HasCheckConstraint("evidences_ai_status_ck", $"ai_status IS NULL OR ai_status IN ({EvidenceCodes.Sql(EvidenceCodes.EvidenceAiStatuses.All)})");
            // Only an uploaded document is read by the AI.
            t.HasCheckConstraint("evidences_ai_document_ck", "ai_status IS NULL OR kind = 'document'");
        });
        // One live record per evidence code in a round; replaced records keep their code for history.
        entity.HasIndex(e => new { e.AccreditationId, e.Code }, "evidences_code_uq").IsUnique()
            .HasFilter("code IS NOT NULL AND status IN ('temporary', 'active')");
        entity.HasIndex(e => new { e.AccreditationId, e.Kind, e.Status }, "evidences_round_ix");
        entity.HasIndex(e => e.DocumentId, "evidences_document_ix");
        entity.HasIndex(e => e.OriginClaimId, "evidences_origin_claim_ix");

        entity.Property(e => e.Id).UseIdentityAlwaysColumn().HasColumnName("id");
        entity.Property(e => e.AccreditationId).HasColumnName("accreditation_id");
        entity.Property(e => e.Code).HasMaxLength(60).HasColumnName("code");
        entity.Property(e => e.Title).HasMaxLength(300).HasColumnName("title");
        entity.Property(e => e.Kind).HasColumnName("kind");
        entity.Property(e => e.Status).HasColumnName("status");
        entity.Property(e => e.Summary).HasMaxLength(4000).HasColumnName("summary");
        entity.Property(e => e.DocumentId).HasColumnName("document_id");
        entity.Property(e => e.LmsSource).HasColumnName("lms_source");
        entity.Property(e => e.SourceRef).HasColumnType("jsonb").HasColumnName("source_ref");
        entity.Property(e => e.Payload).HasColumnType("jsonb").HasColumnName("payload");
        entity.Property(e => e.Sha256).HasMaxLength(64).IsFixedLength().HasColumnName("sha256");
        entity.Property(e => e.CapturedAt).HasColumnName("captured_at");
        entity.Property(e => e.OriginClaimId).HasColumnName("origin_claim_id");
        entity.Property(e => e.ExcerptText).HasMaxLength(8000).HasColumnName("excerpt_text");
        entity.Property(e => e.Locator).HasMaxLength(60).HasColumnName("locator");
        entity.Property(e => e.SupersededById).HasColumnName("superseded_by_id");
        entity.Property(e => e.DocType).HasMaxLength(40).HasColumnName("doc_type");
        entity.Property(e => e.AiStatus).HasColumnName("ai_status");
        entity.Property(e => e.AiSummary).HasMaxLength(1000).HasColumnName("ai_summary");
        entity.Property(e => e.AiDocType).HasMaxLength(40).HasColumnName("ai_doc_type");
        entity.Property(e => e.AiError).HasMaxLength(2000).HasColumnName("ai_error");
        entity.Property(e => e.AiModel).HasMaxLength(120).HasColumnName("ai_model");
        entity.Property(e => e.AiPromptVersion).HasMaxLength(60).HasColumnName("ai_prompt_version");
        entity.Property(e => e.AiAnalyzedAt).HasColumnName("ai_analyzed_at");
        entity.Property(e => e.CreatedBy).HasColumnName("created_by");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()").HasColumnName("created_at");
        entity.Property(e => e.UpdatedAt).HasDefaultValueSql("now()").HasColumnName("updated_at");

        entity.HasOne<ProgramAccreditation>().WithMany()
            .HasForeignKey(e => e.AccreditationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("evidences_accreditation_id_fkey");
        entity.HasOne<SourceDocument>().WithMany()
            .HasForeignKey(e => e.DocumentId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("evidences_document_id_fkey");
        // A temporary excerpt outlives a re-extracted claim; it only loses the back-pointer.
        entity.HasOne<SarClaim>().WithMany()
            .HasForeignKey(e => e.OriginClaimId)
            .OnDelete(DeleteBehavior.SetNull)
            .HasConstraintName("evidences_origin_claim_id_fkey");
        entity.HasOne<Evidence>().WithMany()
            .HasForeignKey(e => e.SupersededById)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("evidences_superseded_by_id_fkey");
    }
}
