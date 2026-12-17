using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ObeAunQa.Modules.Accreditation.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Presentation;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation;

public static class AccreditationModule
{
    public static readonly ModuleDescriptor Descriptor = new(
        "accreditation", "Kiểm định AUN-QA", "SV4 - Đức Anh", "/api/accreditation",
        "Quản lý phiên bản khung AUN-QA, tiêu chí và yêu cầu đánh giá.");

    public static IServiceCollection AddAccreditationModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AccreditationDbContext>(options => options.UseNpgsql(configuration.GetConnectionString("Postgres"), p => p.MigrationsHistoryTable("__EFMigrationsHistory", "accreditation")));
        services.AddScoped<IAccreditationRepository, EfAccreditationRepository>();
        services.AddScoped<AccreditationService>();
        services.AddScoped<IProgramAccreditationRepository, EfProgramAccreditationRepository>();
        services.AddScoped<ProgramAccreditationService>();
        services.Configure<DocumentStorageOptions>(o => {
            o.Endpoint = configuration["OBJECT_STORAGE_ENDPOINT"] ?? "";
            o.Bucket = configuration["OBJECT_STORAGE_BUCKET"] ?? "";
            o.AccessKey = configuration["OBJECT_STORAGE_ACCESS_KEY"] ?? "";
            o.SecretKey = configuration["OBJECT_STORAGE_SECRET_KEY"] ?? "";
            o.Secure = bool.TryParse(configuration["OBJECT_STORAGE_SECURE"], out var secure) && secure;
        });
        services.AddScoped<MinioDocumentLibrary>();
        services.AddScoped<IDocumentLibrary>(sp => sp.GetRequiredService<MinioDocumentLibrary>());
        services.AddScoped<IEvidenceFileLibrary>(sp => sp.GetRequiredService<MinioDocumentLibrary>());
        services.AddScoped<IDocumentCatalog, EfDocumentCatalog>();
        services.AddScoped<IEvidenceRepository, EfEvidenceRepository>();
        services.AddScoped<EvidenceService>();
        services.AddScoped<LmsEvidenceService>();
        // AI SAR check: same Python host and shared key as the Knowledge module.
        services.Configure<AccreditationAiOptions>(o => {
            o.Url = configuration["AI_SERVICE_URL"] ?? "http://localhost:8000";
            o.SharedKey = configuration["AI_SERVICE_KEY"] ?? "";
        });
        // Longer than the AI service allows itself for one SAR (9 minutes), shorter than the worker lease (20 minutes).
        services.AddHttpClient<ISarPipeline, PythonSarPipeline>(http => http.Timeout = TimeSpan.FromMinutes(12));
        services.AddScoped<ISarRepository, EfSarRepository>();
        services.AddScoped<SarService>();
        services.AddScoped<SarProcessor>();
        services.AddHostedService<SarProcessingWorker>();
        services.AddScoped<IGapRepository, EfGapRepository>();
        services.AddScoped<GapService>();
        services.AddScoped<IAiUsageRepository, EfAiUsageRepository>();
        services.AddScoped<EvidenceAiService>();
        services.AddScoped<ISelfAssessmentRepository, EfSelfAssessmentRepository>();
        services.AddScoped<ISelfAssessmentExporter, SelfAssessmentExporter>();
        services.AddScoped<SelfAssessmentService>();
        // Knowledge base ingestion (SV4 side of the RAG split); SV5 reads through IKnowledgeIndex / IKnowledgeIngestion.
        services.AddScoped<IKnowledgeIndexRepository, EfKnowledgeIndexRepository>();
        services.AddScoped<KnowledgeIndexer>();
        services.AddScoped<KnowledgeIndexService>();
        services.AddScoped<IKnowledgeIndex>(sp => sp.GetRequiredService<KnowledgeIndexService>());
        services.AddScoped<IKnowledgeIngestion>(sp => sp.GetRequiredService<KnowledgeIndexService>());
        services.AddHostedService<KnowledgeIndexWorker>();
        services.AddExceptionHandler<AccreditationExceptionHandler>();
        return services;
    }

    public static IEndpointRouteBuilder MapAccreditationModule(this IEndpointRouteBuilder endpoints)
    {
        // The AUN-QA catalogue is shared: every signed-in role reads published versions; only the global admin changes it.
        var group = endpoints.MapGroup(Descriptor.ApiPrefix).WithTags("Accreditation")
            .RequireAuthorization(AuthorizationPolicies.PasswordChanged);
        group.MapGet("/health", () => Results.Ok(new ModuleHealth(Descriptor.Key,"ready",DateTimeOffset.UtcNow)));
        group.MapGet("/capabilities", () => Results.Ok(new[] { "aun-framework-versioning", "aun-criteria", "aun-requirements", "framework-import" }));
        group.MapGet("/frameworks", async (AccreditationService service, ICurrentUser user, CancellationToken ct, string? status=null, string? q=null)
            => Results.Ok(await service.GetFrameworksAsync(user.Role==SystemRoles.Admin?status:"published",q,ct)));
        group.MapGet("/frameworks/{id:long:min(1)}", async (long id, AccreditationService service, IAccessControlService access, CancellationToken ct)
            => await access.CanReadFrameworkAsync(id,ct)?Results.Ok(await service.GetFrameworkAsync(id,ct)):Results.Forbid()).WithName("GetAunFramework");
        group.MapGet("/frameworks/{id:long:min(1)}/tree", async (long id, AccreditationService service, IAccessControlService access, CancellationToken ct, string? language=null)
            => await access.CanReadFrameworkAsync(id,ct)?Results.Ok(await service.GetTreeAsync(id,language,ct)):Results.Forbid());
        group.MapPost("/frameworks", async (CreateFrameworkRequest request, AccreditationService service, CancellationToken ct) =>
        {
            var id=await service.CreateFrameworkAsync(request,ct);
            return Results.CreatedAtRoute("GetAunFramework",new{id},await service.GetFrameworkAsync(id,ct));
        }).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapPut("/frameworks/{id:long:min(1)}", async (long id,UpdateFrameworkRequest request,AccreditationService service,CancellationToken ct)
            => {await service.UpdateFrameworkAsync(id,request,ct);return Results.Ok(await service.GetFrameworkAsync(id,ct));}).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapDelete("/frameworks/{id:long:min(1)}", async (long id, AccreditationService service, CancellationToken ct)
            => { await service.DeleteFrameworkAsync(id,ct); return Results.NoContent(); }).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapPost("/frameworks/{id:long:min(1)}/criteria", async (long id, CriterionRequest request, AccreditationService service, CancellationToken ct)
            => Results.Created($"{Descriptor.ApiPrefix}/frameworks/{id}/tree",new{id=await service.AddCriterionAsync(id,request,ct)})).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapPut("/frameworks/{id:long:min(1)}/criteria/{criterionId:long:min(1)}", async (long id,long criterionId,CriterionRequest request,AccreditationService service,CancellationToken ct)
            => {await service.UpdateCriterionAsync(id,criterionId,request,ct);return Results.NoContent();}).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapDelete("/frameworks/{id:long:min(1)}/criteria/{criterionId:long:min(1)}", async (long id,long criterionId,AccreditationService service,CancellationToken ct)
            => {await service.DeleteCriterionAsync(id,criterionId,ct);return Results.NoContent();}).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapPost("/frameworks/{id:long:min(1)}/criteria/{criterionId:long:min(1)}/requirements", async (long id,long criterionId,RequirementRequest request,AccreditationService service,CancellationToken ct)
            => Results.Created($"{Descriptor.ApiPrefix}/frameworks/{id}/tree",new{id=await service.AddRequirementAsync(id,criterionId,request,ct)})).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapPut("/frameworks/{id:long:min(1)}/requirements/{requirementId:long:min(1)}", async (long id,long requirementId,RequirementRequest request,AccreditationService service,CancellationToken ct)
            => {await service.UpdateRequirementAsync(id,requirementId,request,ct);return Results.NoContent();}).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapDelete("/frameworks/{id:long:min(1)}/requirements/{requirementId:long:min(1)}", async (long id,long requirementId,AccreditationService service,CancellationToken ct)
            => {await service.DeleteRequirementAsync(id,requirementId,ct);return Results.NoContent();}).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapPost("/framework-imports/preview", (FrameworkImportRequest request, AccreditationService service)
            => Results.Ok(service.PreviewImport(request))).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapPost("/framework-imports", async (FrameworkImportRequest request, AccreditationService service, CancellationToken ct) =>
        {
            var id=await service.ImportAsync(request,ct);
            return Results.CreatedAtRoute("GetAunFramework",new{id},await service.GetFrameworkAsync(id,ct));
        }).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapPost("/frameworks/{id:long:min(1)}/publish", async (long id,AccreditationService service,CancellationToken ct)
            => {await service.PublishAsync(id,ct);return Results.Ok(await service.GetFrameworkAsync(id,ct));}).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapPost("/frameworks/{id:long:min(1)}/retire", async (long id,AccreditationService service,CancellationToken ct)
            => {await service.RetireAsync(id,ct);return Results.Ok(await service.GetFrameworkAsync(id,ct));}).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapPut("/frameworks/{id:long:min(1)}/criteria/{criterionId:long:min(1)}/translations/{language}", async (long id,long criterionId,string language,TranslationText request,AccreditationService service,CancellationToken ct)
            => {await service.UpsertCriterionTranslationAsync(id,criterionId,language,request,ct);return Results.NoContent();}).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        group.MapPut("/frameworks/{id:long:min(1)}/requirements/{requirementId:long:min(1)}/translations/{language}", async (long id,long requirementId,string language,TranslationText request,AccreditationService service,CancellationToken ct)
            => {await service.UpsertRequirementTranslationAsync(id,requirementId,language,request,ct);return Results.NoContent();}).RequireAuthorization(AuthorizationPolicies.GlobalAdminOnly);
        endpoints.MapAccreditationDirectory(Descriptor.ApiPrefix);
        endpoints.MapEvidenceEndpoints(Descriptor.ApiPrefix);
        endpoints.MapSarEndpoints(Descriptor.ApiPrefix);
        endpoints.MapGapEndpoints(Descriptor.ApiPrefix);
        endpoints.MapSelfAssessmentEndpoints(Descriptor.ApiPrefix);
        return endpoints;
    }
}
