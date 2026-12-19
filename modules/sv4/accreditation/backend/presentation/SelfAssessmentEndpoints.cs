using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Presentation;

// AI self-assessment report of an accreditation round. Role and programme checks live in SelfAssessmentService.
internal static class SelfAssessmentEndpoints
{
    public static IEndpointRouteBuilder MapSelfAssessmentEndpoints(this IEndpointRouteBuilder endpoints, string prefix)
    {
        var group = endpoints.MapGroup(prefix + "/accreditations/{accreditationId:long:min(1)}/self-assessments")
            .WithTags("Accreditation Self-Assessment").RequireAuthorization(AuthorizationPolicies.PasswordChanged);
        group.AddEndpointFilter(async (context, next) => { context.HttpContext.Response.Headers.CacheControl = "no-store"; return await next(context); });

        group.MapGet("", async (long accreditationId, SelfAssessmentService service, CancellationToken ct)
            => Results.Ok(await service.ListAsync(accreditationId, ct)));
        group.MapPost("", async (long accreditationId, CreateSelfAssessmentRequest request, SelfAssessmentService service, CancellationToken ct)
            => Results.Ok(await service.CreateAsync(accreditationId, request, ct)));
        group.MapGet("/{reportId:long:min(1)}", async (long accreditationId, long reportId, SelfAssessmentService service, CancellationToken ct)
            => Results.Ok(await service.GetAsync(accreditationId, reportId, ct)));
        group.MapDelete("/{reportId:long:min(1)}", async (long accreditationId, long reportId, SelfAssessmentService service, CancellationToken ct) =>
        {
            await service.DeleteAsync(accreditationId, reportId, ct);
            return Results.NoContent();
        });
        group.MapPost("/{reportId:long:min(1)}/sections/{sectionId:long:min(1)}/generate",
                async (long accreditationId, long reportId, long sectionId, SelfAssessmentService service, CancellationToken ct)
                    => Results.Ok(await service.GenerateAsync(accreditationId, reportId, sectionId, ct)))
            .RequireRateLimiting("report-work");
        group.MapPut("/{reportId:long:min(1)}/sections/{sectionId:long:min(1)}",
            async (long accreditationId, long reportId, long sectionId, UpdateReportSectionRequest request, SelfAssessmentService service, CancellationToken ct)
                => Results.Ok(await service.UpdateSectionAsync(accreditationId, reportId, sectionId, request, ct)));
        group.MapPost("/{reportId:long:min(1)}/sections/{sectionId:long:min(1)}/approve",
            async (long accreditationId, long reportId, long sectionId, ReportRevisionRequest request, SelfAssessmentService service, CancellationToken ct)
                => Results.Ok(await service.ApproveSectionAsync(accreditationId, reportId, sectionId, request, ct)));
        group.MapPost("/{reportId:long:min(1)}/sections/{sectionId:long:min(1)}/reopen",
            async (long accreditationId, long reportId, long sectionId, ReportRevisionRequest request, SelfAssessmentService service, CancellationToken ct)
                => Results.Ok(await service.ReopenSectionAsync(accreditationId, reportId, sectionId, request, ct)));
        group.MapPost("/{reportId:long:min(1)}/approve", async (long accreditationId, long reportId, SelfAssessmentService service, CancellationToken ct)
            => Results.Ok(await service.ApproveAsync(accreditationId, reportId, ct)));
        group.MapPost("/{reportId:long:min(1)}/reopen", async (long accreditationId, long reportId, SelfAssessmentService service, CancellationToken ct)
            => Results.Ok(await service.ReopenAsync(accreditationId, reportId, ct)));
        group.MapPost("/{reportId:long:min(1)}/save-evidence", async (long accreditationId, long reportId, SelfAssessmentService service, CancellationToken ct)
            => Results.Ok(await service.SaveAsEvidenceAsync(accreditationId, reportId, ct)));
        group.MapGet("/{reportId:long:min(1)}/export", async (long accreditationId, long reportId, HttpContext http, SelfAssessmentService service,
            CancellationToken ct, string? format = null) =>
        {
            var (name, type, content) = await service.ExportAsync(accreditationId, reportId, format, ct);
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(content, type, name);
        });
        return endpoints;
    }
}
