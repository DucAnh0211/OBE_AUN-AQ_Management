using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Presentation;

// AI SAR check: upload a SAR to an accreditation round; its outline is mapped to AUN-QA by a person, a background worker
// cuts the content at that outline, and the AI extracts claims per requirement on request.
internal static class SarEndpoints
{
    private const int MaxUploadBytes = 20 * 1024 * 1024;

    public static IEndpointRouteBuilder MapSarEndpoints(this IEndpointRouteBuilder endpoints, string prefix)
    {
        var group = endpoints.MapGroup(prefix + "/accreditations/{accreditationId:long:min(1)}/sars")
            .WithTags("Accreditation SAR").RequireAuthorization(AuthorizationPolicies.PasswordChanged);

        group.MapGet("", async (long accreditationId, SarService service, CancellationToken ct)
            => Results.Ok(await service.ListAsync(accreditationId, ct)));
        group.MapPost("", async (long accreditationId, HttpContext http, SarService service, CancellationToken ct) =>
        {
            if (!http.Request.HasFormContentType) throw new DocumentException(400, "Yêu cầu phải chứa file multipart.");
            if (http.Request.ContentLength > MaxUploadBytes + 1024 * 1024) throw new DocumentException(413, "File vượt giới hạn 20 MB.");
            var feature = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = MaxUploadBytes + 1024 * 1024;
            var form = await http.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null || form.Files.Count != 1 || file.Length is <= 0 or > MaxUploadBytes)
                throw new DocumentException(400, "Chọn một file SAR PDF, DOCX, TXT hoặc Markdown, tối đa 20 MB.");
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            var created = await service.UploadAsync(accreditationId, form["title"].FirstOrDefault(), file.FileName, buffer.ToArray(), ct);
            return Results.Accepted($"{prefix}/accreditations/{accreditationId}/sars/{created.Id}", created);
        }).RequireRateLimiting("report-work");
        group.MapGet("/{sarId:long:min(1)}", async (long accreditationId, long sarId, SarService service, CancellationToken ct)
            => Results.Ok(await service.GetAsync(accreditationId, sarId, ct)));
        // Served as a download (octet-stream, nosniff); the page shows a PDF from the bytes it fetched.
        group.MapGet("/{sarId:long:min(1)}/original", async (long accreditationId, long sarId, HttpContext http, SarService service, CancellationToken ct) =>
        {
            var (document, content) = await service.ReadOriginalAsync(accreditationId, sarId, ct);
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(content, "application/octet-stream", document.FileName);
        });
        group.MapPost("/{sarId:long:min(1)}/process", async (long accreditationId, long sarId, SarService service, CancellationToken ct)
            => Results.Accepted($"{prefix}/accreditations/{accreditationId}/sars/{sarId}", await service.ProcessAsync(accreditationId, sarId, ct)))
            .RequireRateLimiting("report-work");
        // Outline and its mapping to AUN-QA, confirmed by a person before the content is cut.
        group.MapGet("/{sarId:long:min(1)}/outline", async (long accreditationId, long sarId, SarService service, CancellationToken ct)
            => Results.Ok(await service.OutlineAsync(accreditationId, sarId, ct)));
        group.MapPut("/{sarId:long:min(1)}/outline/{nodeId:long:min(1)}", async (long accreditationId, long sarId, long nodeId, MapOutlineNodeRequest request,
                SarService service, CancellationToken ct)
            => Results.Ok(await service.MapNodeAsync(accreditationId, sarId, nodeId, request, ct)));
        group.MapPost("/{sarId:long:min(1)}/outline/accept", async (long accreditationId, long sarId, AcceptSuggestionsRequest request,
                SarService service, CancellationToken ct)
            => Results.Ok(await service.AcceptSuggestionsAsync(accreditationId, sarId, request, ct)));
        group.MapPost("/{sarId:long:min(1)}/outline/confirm", async (long accreditationId, long sarId, SarService service, CancellationToken ct)
            => Results.Accepted($"{prefix}/accreditations/{accreditationId}/sars/{sarId}", await service.ConfirmOutlineAsync(accreditationId, sarId, ct)))
            .RequireRateLimiting("report-work");
        group.MapPost("/{sarId:long:min(1)}/outline/reopen", async (long accreditationId, long sarId, SarService service, CancellationToken ct)
            => Results.Ok(await service.ReopenOutlineAsync(accreditationId, sarId, ct)));

        group.MapGet("/{sarId:long:min(1)}/sections", async (long accreditationId, long sarId, SarService service, CancellationToken ct)
            => Results.Ok(await service.SectionsAsync(accreditationId, sarId, ct)));
        group.MapGet("/{sarId:long:min(1)}/sections/{sectionId:long:min(1)}", async (long accreditationId, long sarId, long sectionId, SarService service, CancellationToken ct)
            => Results.Ok(await service.SectionAsync(accreditationId, sarId, sectionId, ct)));
        // AI claims of one section, run in the background when a person asks for it (needs LLM_API_KEY).
        group.MapPost("/{sarId:long:min(1)}/sections/{sectionId:long:min(1)}/analyze", async (long accreditationId, long sarId, long sectionId,
                SarService service, CancellationToken ct)
            => Results.Accepted($"{prefix}/accreditations/{accreditationId}/sars/{sarId}/sections/{sectionId}",
                await service.AnalyzeAsync(accreditationId, sarId, sectionId, ct)))
            .RequireRateLimiting("report-work");
        // A picture cut out of the SAR. Sent as a download (octet-stream, nosniff); the page shows it from the bytes it fetched.
        group.MapGet("/{sarId:long:min(1)}/blocks/{blockId:long:min(1)}/image", async (long accreditationId, long sarId, long blockId, HttpContext http,
            SarService service, CancellationToken ct) =>
        {
            var (content, _) = await service.BlockImageAsync(accreditationId, sarId, blockId, ct);
            http.Response.Headers.CacheControl = "private, max-age=3600";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(content, "application/octet-stream");
        });
        group.MapGet("/{sarId:long:min(1)}/claims", async (long accreditationId, long sarId, SarService service, CancellationToken ct,
                [FromQuery] long? requirementId = null, [FromQuery] string? status = null)
            => Results.Ok(await service.ClaimsAsync(accreditationId, sarId, requirementId, status, ct)));
        group.MapPost("/{sarId:long:min(1)}/claims/{claimId:long:min(1)}/review", async (long accreditationId, long sarId, long claimId,
                ReviewClaimRequest request, SarService service, CancellationToken ct)
            => Results.Ok(await service.ReviewAsync(accreditationId, sarId, claimId, request, ct)));

        // AI SAR check against the rubric: every section not analysed yet is queued (claims, then the check of its requirement).
        group.MapPost("/{sarId:long:min(1)}/analyze-all", async (long accreditationId, long sarId, SarService service, CancellationToken ct)
            => Results.Accepted($"{prefix}/accreditations/{accreditationId}/sars/{sarId}/checks", await service.AnalyzeAllAsync(accreditationId, sarId, ct)))
            .RequireRateLimiting("report-work");
        group.MapGet("/{sarId:long:min(1)}/checks", async (long accreditationId, long sarId, SarService service, CancellationToken ct,
                [FromQuery] long? requirementId = null)
            => Results.Ok(await service.ChecksAsync(accreditationId, sarId, requirementId, ct)));
        group.MapPut("/{sarId:long:min(1)}/findings/{findingId:long:min(1)}/review", async (long accreditationId, long sarId, long findingId,
                ReviewFindingRequest request, SarService service, CancellationToken ct)
            => Results.Ok(await service.ReviewFindingAsync(accreditationId, sarId, findingId, request, ct)));
        // JSON (with the section texts, for re-checking quotes) or CSV (one row per checkpoint, for review in a spreadsheet).
        group.MapGet("/{sarId:long:min(1)}/checks/export", async (long accreditationId, long sarId, HttpContext http, SarService service,
                CancellationToken ct, [FromQuery] string? format = null) =>
        {
            var export = await service.ExportAsync(accreditationId, sarId, ct);
            http.Response.Headers.CacheControl = "no-store";
            if (!string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase)) return Results.Ok(export);
            return Results.File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(SarCheckCsv.Write(export))).ToArray(),
                "text/csv; charset=utf-8", $"sar-{sarId}-rubric.csv");
        });
        group.MapGet("/{sarId:long:min(1)}/ai-usage", async (long accreditationId, long sarId, SarService service, CancellationToken ct)
            => Results.Ok(await service.UsageAsync(accreditationId, sarId, ct)));
        return endpoints;
    }
}
