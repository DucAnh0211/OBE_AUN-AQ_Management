using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Presentation;

// UC20–UC23. Role and programme checks live in EvidenceService so every entry point applies the same rules.
internal static class EvidenceEndpoints
{
    private const int MaxUploadBytes = 20 * 1024 * 1024;

    public static IEndpointRouteBuilder MapEvidenceEndpoints(this IEndpointRouteBuilder endpoints, string prefix)
    {
        endpoints.MapGet(prefix + "/frameworks/{frameworkId:long:min(1)}/evidence-expectations",
                async (long frameworkId, EvidenceService service, CancellationToken ct) => Results.Ok(await service.ExpectationsAsync(frameworkId, ct)))
            .WithTags("Accreditation Evidence").RequireAuthorization(AuthorizationPolicies.PasswordChanged);
        // Rubric of the AI SAR check: checkpoints per requirement with the guide's diagnostic questions.
        endpoints.MapGet(prefix + "/frameworks/{frameworkId:long:min(1)}/checkpoints",
                async (long frameworkId, SarService service, CancellationToken ct) => Results.Ok(await service.CheckpointsAsync(frameworkId, ct)))
            .WithTags("Accreditation SAR").RequireAuthorization(AuthorizationPolicies.PasswordChanged);
        endpoints.MapGet(prefix + "/accreditations/{accreditationId:long:min(1)}/ai-usage",
                async (long accreditationId, SarService service, CancellationToken ct) => Results.Ok(await service.UsageAsync(accreditationId, null, ct)))
            .WithTags("Accreditation SAR").RequireAuthorization(AuthorizationPolicies.PasswordChanged);

        var group = endpoints.MapGroup(prefix + "/accreditations/{accreditationId:long:min(1)}/evidences")
            .WithTags("Accreditation Evidence").RequireAuthorization(AuthorizationPolicies.PasswordChanged);

        group.MapGet("", async (long accreditationId, EvidenceService service, CancellationToken ct,
                [FromQuery(Name = "q")] string? search = null, [FromQuery] string? kind = null, [FromQuery] string? status = null,
                [FromQuery] long? requirementId = null, [FromQuery] long? programCourseId = null, [FromQuery] string? code = null, [FromQuery] int page = 1,
                [FromQuery] string? docType = null)
            => Results.Ok(await service.SearchAsync(accreditationId, new EvidenceSearchFilter(search, kind, status, requirementId, programCourseId, code, docType),
                page, ct)));
        group.MapGet("/{id:long:min(1)}", async (long accreditationId, long id, EvidenceService service, CancellationToken ct)
            => Results.Ok(await service.GetAsync(accreditationId, id, ct)));
        group.MapGet("/{id:long:min(1)}/original", async (long accreditationId, long id, HttpContext http, EvidenceService service, CancellationToken ct) =>
        {
            var (document, content) = await service.ReadOriginalAsync(accreditationId, id, ct);
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(content, "application/octet-stream", document.FileName);
        });

        // Multipart: file, title, optional code, summary and requirementIds (comma-separated or repeated).
        group.MapPost("/documents", async (long accreditationId, HttpContext http, EvidenceService service, CancellationToken ct) =>
        {
            if (!http.Request.HasFormContentType) throw new DocumentException(400, "Yêu cầu phải chứa file multipart.");
            if (http.Request.ContentLength > MaxUploadBytes + 1024 * 1024) throw new DocumentException(413, "File vượt giới hạn 20 MB.");
            var feature = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = MaxUploadBytes + 1024 * 1024;
            var form = await http.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null || form.Files.Count != 1 || file.Length is <= 0 or > MaxUploadBytes)
                throw new DocumentException(400, "Chọn một file PDF, DOCX, TXT hoặc Markdown, tối đa 20 MB.");
            var requirementIds = new List<long>();
            foreach (var part in form["requirementIds"].SelectMany(v => (v ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
                requirementIds.Add(long.TryParse(part, out var value) && value > 0 ? value
                    : throw new AccreditationValidationException("Dữ liệu minh chứng không hợp lệ.", new Dictionary<string, string[]> { ["requirementIds"] = ["Mã tiêu chí không hợp lệ."] }));
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            var created = await service.UploadDocumentAsync(accreditationId, new EvidenceUpload(form["title"].FirstOrDefault(), form["code"].FirstOrDefault(),
                form["summary"].FirstOrDefault(), file.FileName, buffer.ToArray(), requirementIds), ct);
            return Results.Created($"{prefix}/accreditations/{accreditationId}/evidences/{created.Id}", created);
        }).RequireRateLimiting("report-work");

        // lms_data generated from the academic module; regenerating the same source and version replaces the frozen copy.
        group.MapPost("/lms", async (long accreditationId, GenerateLmsEvidenceRequest request, LmsEvidenceService service, CancellationToken ct) =>
        {
            var created = await service.GenerateAsync(accreditationId, request, ct);
            return Results.Created($"{prefix}/accreditations/{accreditationId}/evidences/{created.Id}", created);
        }).RequireRateLimiting("report-work");
        group.MapGet("/{id:long:min(1)}/payload", async (long accreditationId, long id, LmsEvidenceService service, CancellationToken ct)
            => Results.Text(await service.PayloadAsync(accreditationId, id, ct), "application/json"));

        group.MapPut("/{id:long:min(1)}", async (long accreditationId, long id, UpdateEvidenceRequest request, EvidenceService service, CancellationToken ct)
            => Results.Ok(await service.UpdateAsync(accreditationId, id, request, ct)));
        // AI Evidence Assistant on an uploaded document: summary, type and requirement proposals (needs LLM_API_KEY; images are skipped).
        group.MapPost("/{id:long:min(1)}/analyze", async (long accreditationId, long id, EvidenceAiService service, CancellationToken ct)
            => Results.Ok(await service.AnalyzeAsync(accreditationId, id, ct)))
            .RequireRateLimiting("report-work");
        group.MapPost("/{id:long:min(1)}/disable", async (long accreditationId, long id, EvidenceService service, CancellationToken ct) =>
        {
            await service.DisableAsync(accreditationId, id, ct);
            return Results.NoContent();
        });

        // Edges. PUT creates (or confirms) a reviewer-made edge; /confirm accepts a machine-made one.
        group.MapPut("/{id:long:min(1)}/requirements/{requirementId:long:min(1)}", async (long accreditationId, long id, long requirementId, EvidenceService service, CancellationToken ct)
            => Results.Ok(await service.LinkRequirementAsync(accreditationId, id, requirementId, ct)));
        group.MapPost("/{id:long:min(1)}/requirements/{requirementId:long:min(1)}/confirm", async (long accreditationId, long id, long requirementId, EvidenceService service, CancellationToken ct)
            => Results.Ok(await service.ConfirmRequirementAsync(accreditationId, id, requirementId, ct)));
        group.MapDelete("/{id:long:min(1)}/requirements/{requirementId:long:min(1)}", async (long accreditationId, long id, long requirementId, EvidenceService service, CancellationToken ct)
            => Results.Ok(await service.UnlinkRequirementAsync(accreditationId, id, requirementId, ct)));

        group.MapPut("/{id:long:min(1)}/claims/{claimId:long:min(1)}", async (long accreditationId, long id, long claimId, EvidenceService service, CancellationToken ct)
            => Results.Ok(await service.LinkClaimAsync(accreditationId, id, claimId, ct)));
        group.MapPost("/{id:long:min(1)}/claims/{claimId:long:min(1)}/confirm", async (long accreditationId, long id, long claimId, EvidenceService service, CancellationToken ct)
            => Results.Ok(await service.ConfirmClaimAsync(accreditationId, id, claimId, ct)));
        group.MapDelete("/{id:long:min(1)}/claims/{claimId:long:min(1)}", async (long accreditationId, long id, long claimId, EvidenceService service, CancellationToken ct)
            => Results.Ok(await service.UnlinkClaimAsync(accreditationId, id, claimId, ct)));

        group.MapPut("/{id:long:min(1)}/courses/{programCourseId:long:min(1)}", async (long accreditationId, long id, long programCourseId, EvidenceService service, CancellationToken ct,
                [FromQuery] long versionId = 0)
            => versionId < 1
                ? throw new AccreditationValidationException("Học phần không hợp lệ.", new Dictionary<string, string[]> { ["versionId"] = ["Chọn phiên bản CTĐT của học phần."] })
                : Results.Ok(await service.LinkCourseAsync(accreditationId, id, versionId, programCourseId, ct)));
        group.MapDelete("/{id:long:min(1)}/courses/{programCourseId:long:min(1)}", async (long accreditationId, long id, long programCourseId, EvidenceService service, CancellationToken ct)
            => Results.Ok(await service.UnlinkCourseAsync(accreditationId, id, programCourseId, ct)));
        return endpoints;
    }
}
