using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Curriculum.Application;
using ObeAunQa.Modules.Curriculum.Infrastructure;
using ObeAunQa.Modules.Curriculum.Presentation;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Curriculum;

public static class CurriculumModule
{
    public static readonly ModuleDescriptor Descriptor = new(
        "curriculum",
        "Chương trình đào tạo",
        "SV4 + SV5",
        "/api/curriculum",
        "Quản lý CTĐT, học phần, PLO, CLO và các bảng ánh xạ.");

    public static IServiceCollection AddCurriculumModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Thiếu connection string 'ConnectionStrings:Postgres'.");
        }

        services.AddDbContext<CurriculumDbContext>(options => options.UseNpgsql(connectionString,
            postgres => postgres.MigrationsHistoryTable("__EFMigrationsHistory", "curriculum")));
        services.AddScoped<CurriculumWriteSession>();
        services.AddScoped<EfOutcomeService>();
        services.AddScoped<IOutcomeCloneService, EfOutcomeCloneService>();
        services.AddScoped<IOutcomeAnalyticsService>(sp => sp.GetRequiredService<EfOutcomeService>());
        services.AddScoped<IOutcomeReadService>(sp => sp.GetRequiredService<EfOutcomeService>());
        services.AddScoped<IUniversityRepository, EfUniversityRepository>();
        services.AddScoped<IProgramRepository, EfProgramRepository>();
        services.AddScoped<IProgramVersionRepository, EfProgramVersionRepository>();
        services.AddScoped<IProgramCourseRepository, EfProgramCourseRepository>();
        services.AddScoped<IPloRepository, EfPloRepository>();
        services.AddScoped<ICloRepository, EfCloRepository>();
        services.AddScoped<ICoursePloMappingRepository, EfCoursePloMappingRepository>();
        services.AddScoped<ICloPloMappingRepository, EfCloPloMappingRepository>();
        services.AddScoped<ICurriculumAnalysisRepository, EfCurriculumAnalysisRepository>();
        services.AddScoped<ICurriculumReportSource, EfCurriculumReportSource>();
        services.AddScoped<CurriculumService>();
        services.AddScoped<EfAcademicRepository>();
        services.AddScoped<IAcademicRepository>(sp=>sp.GetRequiredService<EfAcademicRepository>());
        services.AddScoped<IGradeCorrectionService, EfGradeCorrectionService>();
        services.AddScoped<IAcademicSheetReader, AcademicSheetReader>();
        services.AddScoped<AcademicService>();
        services.AddScoped<ICourseOfferingRepository, EfCourseOfferingRepository>();
        services.AddScoped<CourseOfferingService>();
        services.AddScoped<ICourseRegistrationRepository, EfCourseRegistrationRepository>();
        services.AddScoped<CourseRegistrationService>();
        services.AddScoped<UniversityService>();
        services.AddScoped<IOrganizationRepository, EfOrganizationRepository>();
        services.AddScoped<OrganizationService>();
        services.AddScoped<IAcademicAccountProvisioner, AcademicAccountProvisioner>();
        services.AddScoped<IStudentDirectoryRepository, EfStudentDirectoryRepository>();
        services.AddScoped<StudentDirectoryService>();
        services.AddExceptionHandler<CurriculumExceptionHandler>();
        return services;
    }

    public static IEndpointRouteBuilder MapCurriculumModule(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(Descriptor.ApiPrefix).WithTags("Curriculum");

        group.MapGet("/health", () => Results.Ok(new ModuleHealth(
            Descriptor.Key,
            "ready",
            DateTimeOffset.UtcNow)));

        group.MapGet("/capabilities", () => Results.Ok(new[]
        {
            "program-versions",
            "courses",
            "plos",
            "clos",
            "curriculum-mapping",
            "org-units",
            "course-offerings",
            "course-registration",
            "gradebooks",
            "transcripts"
        }));

        group.MapGet("/programs", GetProgramsAsync);
        group.MapPost("/programs", CreateProgramAsync).RequireAuthorization(AuthorizationPolicies.CurriculumManagers);
        group.MapGet("/programs/{programId:long:min(1)}", GetProgramAsync)
            .WithName("GetCurriculumProgram");
        group.MapPut("/programs/{programId:long:min(1)}", UpdateProgramAsync).RequireAuthorization(AuthorizationPolicies.CurriculumManagers);
        group.MapDelete("/programs/{programId:long:min(1)}", ArchiveProgramAsync).RequireAuthorization(AuthorizationPolicies.CurriculumManagers);

        group.MapGet("/programs/{programId:long:min(1)}/versions", GetProgramVersionsAsync);
        group.MapPost("/programs/{programId:long:min(1)}/versions", CreateProgramVersionAsync).RequireAuthorization(AuthorizationPolicies.CurriculumManagers);
        group.MapGet("/program-versions/{versionId:long:min(1)}", GetProgramVersionAsync)
            .WithName("GetCurriculumProgramVersion");
        group.MapPut("/program-versions/{versionId:long:min(1)}", UpdateProgramVersionAsync).RequireAuthorization(AuthorizationPolicies.CurriculumManagers);
        group.MapPost("/program-versions/{versionId:long:min(1)}/publish", PublishProgramVersionAsync).RequireAuthorization(AuthorizationPolicies.CurriculumManagers);
        group.MapDelete("/program-versions/{versionId:long:min(1)}", ArchiveProgramVersionAsync).RequireAuthorization(AuthorizationPolicies.CurriculumManagers);

        group.MapGet("/program-versions/{versionId:long:min(1)}/courses", GetProgramCoursesAsync);
        group.MapPost("/program-versions/{versionId:long:min(1)}/courses", CreateProgramCourseAsync).RequireAuthorization(AuthorizationPolicies.CurriculumManagers);
        group.MapGet(
                "/program-versions/{versionId:long:min(1)}/courses/{programCourseId:long:min(1)}",
                GetProgramCourseAsync)
            .WithName("GetCurriculumProgramCourse");
        group.MapPut(
            "/program-versions/{versionId:long:min(1)}/courses/{programCourseId:long:min(1)}",
            UpdateProgramCourseAsync).RequireAuthorization(AuthorizationPolicies.CurriculumManagers);
        group.MapDelete(
            "/program-versions/{versionId:long:min(1)}/courses/{programCourseId:long:min(1)}",
            ArchiveProgramCourseAsync).RequireAuthorization(AuthorizationPolicies.CurriculumManagers);

        group.MapUniversityEndpoints();
        group.MapOutcomeEndpoints();
        group.MapOutcomeAnalytics();
        group.MapAcademicEndpoints();
        group.MapCourseOfferingEndpoints();
        group.MapOrganizationEndpoints();
        group.MapStudentDirectoryEndpoints();

        return endpoints;
    }

    private static async Task<IResult> GetProgramsAsync(
        CurriculumService service,
        ICurrentUser currentUser,
        IAccessControlService access,
        CancellationToken cancellationToken,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery(Name = "q")] string? search = null,
        [FromQuery] bool includeArchived = false,
        [FromQuery] long? universityId = null)
    {
        if (SystemRoles.IsAdmin(currentUser.Role))
            return Results.Ok(await service.GetProgramsAsync(page,pageSize,search,includeArchived,cancellationToken,universityId));
        var allowed = (await access.GetReadableProgramIdsAsync(cancellationToken)).ToHashSet();
        var all = new List<ProgramResponse>();
        for (var fetchPage=1;;fetchPage++)
        {
            var batch=await service.GetProgramsAsync(fetchPage,100,search,false,cancellationToken,universityId);
            all.AddRange(batch.Items.Where(x=>allowed.Contains(x.Id)));
            if(fetchPage>=batch.TotalPages) break;
        }
        page=Math.Max(1,page); pageSize=Math.Clamp(pageSize,1,100);
        var items=all.Skip((page-1)*pageSize).Take(pageSize).ToList();
        return Results.Ok(PagedResult<ProgramResponse>.Create(items,page,pageSize,all.Count));
    }

    private static async Task<IResult> CreateProgramAsync(
        CreateProgramRequest request,
        CurriculumService service,
        CancellationToken cancellationToken)
    {
        var program = await service.CreateProgramAsync(request, cancellationToken);
        return Results.CreatedAtRoute(
            "GetCurriculumProgram",
            new { programId = program.Id },
            program);
    }

    private static async Task<IResult> GetProgramAsync(
        long programId,
        CurriculumService service,
        IAccessControlService access,
        CancellationToken cancellationToken)
    {
        if (!await access.CanReadProgramAsync(programId,cancellationToken)) return Results.Forbid();
        return Results.Ok(await service.GetProgramAsync(programId, cancellationToken));
    }

    private static async Task<IResult> UpdateProgramAsync(
        long programId,
        UpdateProgramRequest request,
        CurriculumService service,
        CancellationToken cancellationToken)
    {
        return Results.Ok(await service.UpdateProgramAsync(
            programId,
            request,
            cancellationToken));
    }

    private static async Task<IResult> ArchiveProgramAsync(
        long programId,
        CurriculumService service,
        CancellationToken cancellationToken)
    {
        await service.ArchiveProgramAsync(programId, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetProgramVersionsAsync(
        long programId,
        CurriculumService service,
        ICurrentUser currentUser,
        IAccessControlService access,
        CancellationToken cancellationToken,
        [FromQuery] bool includeArchived = false)
    {
        if (!await access.CanReadProgramAsync(programId,cancellationToken)) return Results.Forbid();
        var versions = await service.GetProgramVersionsAsync(
            programId,
            SystemRoles.IsAdmin(currentUser.Role) && includeArchived,
            cancellationToken);
        if (SystemRoles.IsAdmin(currentUser.Role)) return Results.Ok(versions);
        var readable = new List<ProgramVersionResponse>();
        foreach (var version in versions)
            if (await access.CanReadVersionAsync(version.Id,cancellationToken)) readable.Add(version);
        return Results.Ok(readable);
    }

    private static async Task<IResult> CreateProgramVersionAsync(
        long programId,
        CreateProgramVersionRequest request,
        CurriculumService service,
        CancellationToken cancellationToken)
    {
        var version = await service.CreateProgramVersionAsync(
            programId,
            request,
            cancellationToken);
        return Results.CreatedAtRoute(
            "GetCurriculumProgramVersion",
            new { versionId = version.Id },
            version);
    }

    private static async Task<IResult> GetProgramVersionAsync(
        long versionId,
        CurriculumService service,
        IAccessControlService access,
        CancellationToken cancellationToken)
    {
        if (!await access.CanReadVersionAsync(versionId,cancellationToken)) return Results.Forbid();
        return Results.Ok(await service.GetProgramVersionAsync(versionId, cancellationToken));
    }

    private static async Task<IResult> UpdateProgramVersionAsync(
        long versionId,
        UpdateProgramVersionRequest request,
        CurriculumService service,
        CancellationToken cancellationToken)
    {
        return Results.Ok(await service.UpdateProgramVersionAsync(
            versionId,
            request,
            cancellationToken));
    }

    private static async Task<IResult> PublishProgramVersionAsync(
        long versionId,
        CurriculumService service,
        CancellationToken cancellationToken)
    {
        return Results.Ok(await service.PublishProgramVersionAsync(versionId, cancellationToken));
    }

    private static async Task<IResult> ArchiveProgramVersionAsync(
        long versionId,
        CurriculumService service,
        CancellationToken cancellationToken)
    {
        await service.ArchiveProgramVersionAsync(versionId, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetProgramCoursesAsync(
        long versionId,
        CurriculumService service,
        ICurrentUser currentUser,
        IAccessControlService access,
        CancellationToken cancellationToken,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery(Name = "q")] string? search = null,
        [FromQuery] string? semester = null,
        [FromQuery] bool includeArchived = false)
    {
        if (!await access.CanReadVersionAsync(versionId,cancellationToken)) return Results.Forbid();
        if (SystemRoles.IsAdmin(currentUser.Role) || currentUser.Role == SystemRoles.Student)
            return Results.Ok(await service.GetProgramCoursesAsync(versionId,page,pageSize,search,semester,
                SystemRoles.IsAdmin(currentUser.Role) && includeArchived,cancellationToken));
        var allowed = (await access.GetReadableCourseIdsAsync(versionId,cancellationToken)).ToHashSet();
        var all = new List<ProgramCourseResponse>();
        for(var fetchPage=1;;fetchPage++)
        {
            var batch=await service.GetProgramCoursesAsync(versionId,fetchPage,100,search,semester,false,cancellationToken);
            all.AddRange(batch.Items.Where(x=>allowed.Contains(x.Id)));
            if(fetchPage>=batch.TotalPages) break;
        }
        page=Math.Max(1,page); pageSize=Math.Clamp(pageSize,1,100);
        var items=all.Skip((page-1)*pageSize).Take(pageSize).ToList();
        return Results.Ok(PagedResult<ProgramCourseResponse>.Create(items,page,pageSize,all.Count));
    }

    private static async Task<IResult> CreateProgramCourseAsync(
        long versionId,
        CreateProgramCourseRequest request,
        CurriculumService service,
        CancellationToken cancellationToken)
    {
        var course = await service.CreateProgramCourseAsync(
            versionId,
            request,
            cancellationToken);
        return Results.CreatedAtRoute(
            "GetCurriculumProgramCourse",
            new { versionId, programCourseId = course.Id },
            course);
    }

    private static async Task<IResult> GetProgramCourseAsync(
        long versionId,
        long programCourseId,
        CurriculumService service,
        IAccessControlService access,
        CancellationToken cancellationToken)
    {
        if (!await access.CanReadCourseAsync(programCourseId,cancellationToken)) return Results.Forbid();
        return Results.Ok(await service.GetProgramCourseAsync(
            versionId,
            programCourseId,
            cancellationToken));
    }

    private static async Task<IResult> UpdateProgramCourseAsync(
        long versionId,
        long programCourseId,
        UpdateProgramCourseRequest request,
        CurriculumService service,
        CancellationToken cancellationToken)
    {
        return Results.Ok(await service.UpdateProgramCourseAsync(
            versionId,
            programCourseId,
            request,
            cancellationToken));
    }

    private static async Task<IResult> ArchiveProgramCourseAsync(
        long versionId,
        long programCourseId,
        CurriculumService service,
        CancellationToken cancellationToken)
    {
        await service.ArchiveProgramCourseAsync(
            versionId,
            programCourseId,
            cancellationToken);
        return Results.NoContent();
    }
}
