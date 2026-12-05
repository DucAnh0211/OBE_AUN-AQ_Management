using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using ObeAunQa.Modules.Accreditation.Infrastructure;

namespace ObeAunQa.Modules.Accreditation.Tests;
public sealed class AccreditationEfModelTests
{
    [Fact]
    public void Framework_state_constraints_and_translation_keys_match_migration()
    {
        using var db=new AccreditationDbContext(new DbContextOptionsBuilder<AccreditationDbContext>().UseNpgsql("Host=localhost;Database=model_only").Options);
        var model=db.GetService<IDesignTimeModel>().Model;
        Assert.All(model.GetEntityTypes(),e=>Assert.Equal("accreditation",e.GetSchema()));
        Assert.Contains(model.GetEntityTypes().Single(e=>e.GetTableName()=="aun_frameworks").GetCheckConstraints(),c=>c.Name=="aun_frameworks_status_ck");
        Assert.Equal(2,model.GetEntityTypes().Single(e=>e.GetTableName()=="aun_requirement_translations").FindPrimaryKey()!.Properties.Count);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public void Aun_framework_tree_is_shared_while_rounds_and_documents_stay_per_school()
    {
        using var db=new AccreditationDbContext(new DbContextOptionsBuilder<AccreditationDbContext>().UseNpgsql("Host=localhost;Database=model_only").Options);
        var model=db.GetService<IDesignTimeModel>().Model;
        foreach(var table in new[]{"aun_frameworks","aun_criteria","aun_criterion_translations","aun_requirements","aun_requirement_translations"})
        {
            var entity=model.GetEntityTypes().Single(e=>e.GetTableName()==table);
            Assert.Null(entity.FindProperty("SchoolId"));
            Assert.Empty(entity.GetDeclaredQueryFilters());
        }
        var unique=model.GetEntityTypes().Single(e=>e.GetTableName()=="aun_frameworks").GetIndexes().Single(i=>i.GetDatabaseName()=="aun_frameworks_code_version_uq");
        Assert.Equal(["Code","Version"],unique.Properties.Select(p=>p.Name));
        foreach(var table in new[]{"program_accreditations","source_documents"})
            Assert.NotNull(model.GetEntityTypes().Single(e=>e.GetTableName()==table).FindProperty("SchoolId"));
    }

    [Fact]
    public void Evidence_graph_is_per_school_and_expectations_are_shared()
    {
        using var db=new AccreditationDbContext(new DbContextOptionsBuilder<AccreditationDbContext>().UseNpgsql("Host=localhost;Database=model_only").Options);
        var model=db.GetService<IDesignTimeModel>().Model;
        IEntityType Table(string name)=>model.GetEntityTypes().Single(e=>e.GetTableName()==name);
        Assert.Null(Table("aun_evidence_expectations").FindProperty("SchoolId"));
        foreach(var table in new[]{"sar_documents","sar_sections","sar_claims","evidences","requirement_claim_links","claim_evidence_links","requirement_evidence_links","evidence_course_links"})
        {
            Assert.NotNull(Table(table).FindProperty("SchoolId"));
            Assert.NotEmpty(Table(table).GetDeclaredQueryFilters());
        }
        // Three edge types of the graph, each unique per pair.
        Assert.Equal(["RequirementId","ClaimId"],Table("requirement_claim_links").FindPrimaryKey()!.Properties.Select(p=>p.Name));
        Assert.Equal(["ClaimId","EvidenceId"],Table("claim_evidence_links").FindPrimaryKey()!.Properties.Select(p=>p.Name));
        Assert.Equal(["RequirementId","EvidenceId"],Table("requirement_evidence_links").FindPrimaryKey()!.Properties.Select(p=>p.Name));
        var evidence=Table("evidences");
        Assert.Contains(evidence.GetCheckConstraints(),c=>c.Name=="evidences_excerpt_ck");
        Assert.Equal("code IS NOT NULL AND status IN ('temporary', 'active')",evidence.GetIndexes().Single(i=>i.GetDatabaseName()=="evidences_code_uq").GetFilter());
        // A temporary excerpt survives re-extraction of its claim.
        Assert.Equal(DeleteBehavior.SetNull,evidence.GetForeignKeys().Single(f=>f.Properties.Single().Name=="OriginClaimId").DeleteBehavior);
    }
}
