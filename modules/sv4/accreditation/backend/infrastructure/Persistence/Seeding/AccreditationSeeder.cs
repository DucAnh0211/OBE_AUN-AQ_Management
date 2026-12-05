using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
namespace ObeAunQa.Modules.Accreditation.Infrastructure;

public sealed class AccreditationSeeder(AccreditationDbContext db)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var framework=await db.AunFrameworks.Include(f=>f.AunCriteria).SingleOrDefaultAsync(f=>f.Code=="AUN-QA-PROGRAMME" && f.Version=="4.0",ct);
        if(framework==null)
        {
            framework=(await Read<AunFramework>(".Data.AunQaProgramme4.json",ct))!;
            if(framework.AunCriteria.Count!=8 || framework.AunCriteria.Sum(c=>c.AunRequirements.Count)!=53)
                throw new InvalidOperationException("Invalid AUN-QA v4.0 seed.");
            framework.PublishedAt=DateTime.UtcNow;
            db.AunFrameworks.Add(framework);
            await db.SaveChangesAsync(ct);
        }
        await SeedExpectationsAsync(framework,ct);
        await SeedCheckpointsAsync(framework,ct);
        await tx.CommitAsync(ct);
    }

    // Rubric of the AI SAR check (the project's split of the official statements). Added once per framework, like the
    // expectations: a running system that already has checkpoints keeps them, edited or not.
    private async Task SeedCheckpointsAsync(AunFramework framework,CancellationToken ct)
    {
        var requirements=await db.AunRequirements.Where(r=>r.Criterion.FrameworkId==framework.Id).ToDictionaryAsync(r=>r.Code,r=>r.Id,ct);
        if(await db.AunRequirementCheckpoints.AnyAsync(c=>requirements.Values.Contains(c.RequirementId),ct)) return;
        var seed=(await Read<RubricSeed>(".Data.AunQaProgramme4Rubric.json",ct))!;
        if(seed.FrameworkCode!=framework.Code || seed.FrameworkVersion!=framework.Version || string.IsNullOrWhiteSpace(seed.RubricVersion)
            || seed.Requirements.Count!=requirements.Count || seed.Requirements.Select(r=>r.Code).Distinct().Count()!=seed.Requirements.Count
            || seed.Requirements.Any(r=>!requirements.ContainsKey(r.Code) || r.Checkpoints.Count is 0 or > 12
                || r.Checkpoints.Any(c=>string.IsNullOrWhiteSpace(c.Text) || c.Text.Length>600 || string.IsNullOrWhiteSpace(c.TextEn) || c.TextEn.Length>600
                    || c.Questions.Count>12 || c.Questions.Any(q=>string.IsNullOrWhiteSpace(q) || q.Length>400))))
            throw new InvalidOperationException("Invalid AUN-QA v4.0 rubric seed.");
        foreach(var requirement in seed.Requirements)
            db.AunRequirementCheckpoints.AddRange(requirement.Checkpoints.Select((c,index)=>new AunRequirementCheckpoint{
                RequirementId=requirements[requirement.Code],Code=$"{requirement.Code}.{(char)('a'+index)}",Ordinal=index+1,
                Text=c.Text.Trim(),TextEn=c.TextEn.Trim(),Questions=c.Questions.Select(q=>q.Trim()).ToArray(),
                QuestionPage=requirement.QuestionPage,RubricVersion=seed.RubricVersion}));
        await db.SaveChangesAsync(ct);
    }

    // Evidence sources listed by the guide. Added once per framework; edited rows are never overwritten.
    private async Task SeedExpectationsAsync(AunFramework framework,CancellationToken ct)
    {
        var criteria=framework.AunCriteria.ToDictionary(c=>c.Code,c=>c.Id);
        if(await db.AunEvidenceExpectations.AnyAsync(e=>criteria.Values.Contains(e.CriterionId),ct)) return;
        var seed=(await Read<ExpectationSeed>(".Data.AunQaProgramme4Evidence.json",ct))!;
        if(seed.FrameworkCode!=framework.Code || seed.FrameworkVersion!=framework.Version || seed.Criteria.Count!=8
            || seed.Criteria.Any(c=>!criteria.ContainsKey(c.Code) || c.Items.Count==0 || c.Items.Select(i=>i.Title).Distinct().Count()!=c.Items.Count)
            || seed.Criteria.SelectMany(c=>c.Items).Any(i=>i.LmsSource!=null && !EvidenceCodes.LmsSources.All.Contains(i.LmsSource)))
            throw new InvalidOperationException("Invalid AUN-QA v4.0 evidence expectation seed.");
        foreach(var criterion in seed.Criteria)
            db.AunEvidenceExpectations.AddRange(criterion.Items.Select((item,index)=>new AunEvidenceExpectation{
                CriterionId=criteria[criterion.Code],Title=item.Title,LmsSource=item.LmsSource,
                Kind=item.LmsSource==null?EvidenceCodes.Kinds.Document:EvidenceCodes.Kinds.LmsData,
                SourcePage=criterion.SourcePage,DisplayOrder=index+1}));
        await db.SaveChangesAsync(ct);
    }

    private static async Task<T?> Read<T>(string suffix,CancellationToken ct)
    {
        var assembly=typeof(AccreditationSeeder).Assembly;
        await using var stream=assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n=>n.EndsWith(suffix,StringComparison.Ordinal)))!;
        return await JsonSerializer.DeserializeAsync<T>(stream,cancellationToken:ct);
    }

    private sealed record ExpectationSeed(string FrameworkCode,string FrameworkVersion,List<CriterionSeed> Criteria);
    private sealed record CriterionSeed(string Code,int SourcePage,List<ItemSeed> Items);
    private sealed record ItemSeed(string Title,string? LmsSource);
    private sealed record RubricSeed(string FrameworkCode,string FrameworkVersion,string RubricVersion,List<RubricRequirementSeed> Requirements);
    private sealed record RubricRequirementSeed(string Code,int? QuestionPage,List<CheckpointSeed> Checkpoints);
    private sealed record CheckpointSeed(string Text,string TextEn,List<string> Questions);
}
