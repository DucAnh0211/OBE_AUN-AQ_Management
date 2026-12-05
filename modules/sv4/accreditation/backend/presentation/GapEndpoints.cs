using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Presentation;

// UC24 dossier status and the AI Evidence Assistant.
internal static class GapEndpoints
{
    public static IEndpointRouteBuilder MapGapEndpoints(this IEndpointRouteBuilder endpoints, string prefix)
    {
        var group = endpoints.MapGroup(prefix + "/accreditations/{accreditationId:long:min(1)}")
            .WithTags("Accreditation Gap Analysis").RequireAuthorization(AuthorizationPolicies.PasswordChanged);
        group.MapGet("/gap", async (long accreditationId, GapService service, CancellationToken ct)
            => Results.Ok(await service.ReportAsync(accreditationId, ct)));
        group.MapPost("/requirements/{requirementId:long:min(1)}/suggestions", async (long accreditationId, long requirementId, GapService service, CancellationToken ct)
            => Results.Ok(await service.SuggestAsync(accreditationId, requirementId, ct)))
            .RequireRateLimiting("report-work");
        return endpoints;
    }
}
