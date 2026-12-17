using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ObeAunQa.Modules.Curriculum.Application;
using ObeAunQa.SharedKernel;
namespace ObeAunQa.Modules.Curriculum.Presentation;

internal static class StudentDirectoryEndpoints
{
    public static void MapStudentDirectoryEndpoints(this RouteGroupBuilder root)
    {
        var students = root.MapGroup("/universities/{universityId:long:min(1)}/students").RequireAuthorization(AuthorizationPolicies.Authenticated);
        students.AddEndpointFilter(async (context, next) => { context.HttpContext.Response.Headers.CacheControl = "no-store"; return await next(context); });
        students.MapGet("", async (long universityId, StudentDirectoryService s, CancellationToken ct, int page = 1, string? search = null) =>
            Results.Ok(await s.StudentsAsync(universityId, page, search, ct)));
        students.MapPut("/{id:long:min(1)}", async (long universityId, long id, UpdateStudent r, StudentDirectoryService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateStudentAsync(universityId, id, r, ct))).RequireAuthorization(AuthorizationPolicies.AdminOnly);
        students.MapGet("/{id:long:min(1)}/transcript", async (long universityId, long id, StudentDirectoryService s, CancellationToken ct) =>
            Results.Ok(await s.TranscriptAsync(universityId, id, ct)));

        root.MapGet("/student-accounts", async (StudentDirectoryService s, CancellationToken ct, string? search = null) =>
            Results.Ok(await s.StudentAccountsAsync(search, ct))).RequireAuthorization(AuthorizationPolicies.AdminOnly);
        // Sinh viên tự đăng ký lớp học phần và theo dõi điểm/CLO/PLO của mình.
        var mine = root.MapGroup("/me").RequireAuthorization(AuthorizationPolicies.Authenticated);
        mine.AddEndpointFilter(async (context, next) => { context.HttpContext.Response.Headers.CacheControl = "no-store"; return await next(context); });
        mine.MapGet("/registration", async (CourseRegistrationService s, CancellationToken ct, string? search = null) => Results.Ok(await s.OpenOfferingsAsync(search, ct)));
        mine.MapGet("/offerings", async (CourseRegistrationService s, CancellationToken ct) => Results.Ok(await s.MyOfferingsAsync(ct)));
        mine.MapGet("/offerings/{offeringId:long:min(1)}", async (long offeringId, CourseRegistrationService s, CancellationToken ct) => Results.Ok(await s.MyOfferingAsync(offeringId, ct)));
        mine.MapPost("/offerings/{offeringId:long:min(1)}", async (long offeringId, CourseRegistrationService s, CancellationToken ct) => Results.Ok(await s.RegisterAsync(offeringId, ct)));
        mine.MapDelete("/offerings/{offeringId:long:min(1)}", async (long offeringId, CourseRegistrationService s, CancellationToken ct) => Results.Ok(await s.CancelAsync(offeringId, ct)));

        root.MapGet("/me/transcript", async (HttpContext http, StudentDirectoryService s, CancellationToken ct) => {
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await s.MyTranscriptAsync(ct));
        }).RequireAuthorization(AuthorizationPolicies.Authenticated);
    }
}
