using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

public partial class AccreditationDbContext : DbContext
{
    private readonly ObeAunQa.SharedKernel.ICurrentUser? currentUser;
    public AccreditationDbContext(DbContextOptions<AccreditationDbContext> options, ObeAunQa.SharedKernel.ICurrentUser? currentUser = null)
        : base(options)
    {
        this.currentUser = currentUser;
    }

    public override async Task<int> SaveChangesAsync(CancellationToken ct = default) {
        await ObeAunQa.SharedKernel.SchoolData.GuardAsync(this, currentUser, ct);
        return await base.SaveChangesAsync(ct);
    }

    public virtual DbSet<AunCriterion> AunCriteria { get; set; }

    public virtual DbSet<AunCriterionTranslation> AunCriterionTranslations { get; set; }

    public virtual DbSet<AunFramework> AunFrameworks { get; set; }

    public virtual DbSet<AunRequirement> AunRequirements { get; set; }

    public virtual DbSet<AunRequirementTranslation> AunRequirementTranslations { get; set; }

    public virtual DbSet<ProgramAccreditation> ProgramAccreditations { get; set; }

    public virtual DbSet<AunEvidenceExpectation> AunEvidenceExpectations { get; set; }

    public virtual DbSet<SarDocument> SarDocuments { get; set; }

    public virtual DbSet<SarSection> SarSections { get; set; }

    public virtual DbSet<SarOutlineNode> SarOutlineNodes { get; set; }

    public virtual DbSet<SarBlock> SarBlocks { get; set; }

    public virtual DbSet<SarClaim> SarClaims { get; set; }

    public virtual DbSet<Evidence> Evidences { get; set; }

    public virtual DbSet<RequirementClaimLink> RequirementClaimLinks { get; set; }

    public virtual DbSet<ClaimEvidenceLink> ClaimEvidenceLinks { get; set; }

    public virtual DbSet<RequirementEvidenceLink> RequirementEvidenceLinks { get; set; }

    public virtual DbSet<EvidenceCourseLink> EvidenceCourseLinks { get; set; }

    public virtual DbSet<AunRequirementCheckpoint> AunRequirementCheckpoints { get; set; }

    public virtual DbSet<SarRequirementCheck> SarRequirementChecks { get; set; }

    public virtual DbSet<SarCheckpointFinding> SarCheckpointFindings { get; set; }

    public virtual DbSet<AiUsageRecord> AiUsage { get; set; }

    public virtual DbSet<KnowledgeJob> KnowledgeJobs { get; set; }

    public virtual DbSet<KnowledgeIndexChunk> KnowledgeChunks { get; set; }

    public virtual DbSet<SelfAssessmentReport> SelfAssessmentReports { get; set; }

    public virtual DbSet<SelfAssessmentSection> SelfAssessmentSections { get; set; }

    public long? ScopeSchoolId => currentUser?.UniversityId;
    public bool ScopeBypass => currentUser == null || currentUser.IsSystemContext || currentUser.Role == "admin" && currentUser.UniversityId == null;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AccreditationDbContext).Assembly);
        // The AUN-QA framework tree is a system-wide catalogue; accreditation rounds and documents stay per school.
        ObeAunQa.SharedKernel.SchoolData.Configure(modelBuilder, this, "ProgressionCode", "WeightCode", "PloBalance",
            nameof(AunFramework), nameof(AunCriterion), nameof(AunCriterionTranslation), nameof(AunRequirement), nameof(AunRequirementTranslation),
            nameof(AunEvidenceExpectation), nameof(AunRequirementCheckpoint));
        modelBuilder.Entity<SourceDocument>().HasQueryFilter("Audience", d => currentUser == null || currentUser.IsSystemContext
            || currentUser.Role != "student" || d.AccessScope == "school" || d.AccessScope == "personal" && d.OwnerUserId == currentUser.UserId);
    }

}
