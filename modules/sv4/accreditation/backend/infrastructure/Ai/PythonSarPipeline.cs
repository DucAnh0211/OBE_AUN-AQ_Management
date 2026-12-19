using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

public sealed class PythonSarPipeline(HttpClient http, IOptions<AccreditationAiOptions> options) : ISarPipeline
{
    private const string Prefix = "/internal/accreditation";

    public async Task<SarPipelineConfiguration> ConfigurationAsync(CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var request = Request(HttpMethod.Get, "/configuration");
            using var response = await http.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode) return new(false, null, null, "Không truy cập được AI service. Kiểm tra AI_SERVICE_URL và AI_SERVICE_KEY.");
            return await response.Content.ReadFromJsonAsync<SarPipelineConfiguration>(timeout.Token)
                ?? new(false, null, null, "AI service trả cấu hình không hợp lệ.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(false, null, null, "AI service chưa phản hồi."); }
        catch (HttpRequestException) { return new(false, null, null, "AI service Python chưa chạy hoặc chưa kết nối được."); }
        catch (JsonException) { return new(false, null, null, "AI service trả cấu hình không hợp lệ."); }
        catch (AiServiceException e) { return new(false, null, null, e.Message); }
    }

    public Task<SarOutlineResult> OutlineAsync(string fileName, byte[] content, IReadOnlyList<SarFrameworkCriterionInput> framework, CancellationToken ct) =>
        UploadAsync<SarOutlineResult>("/sar/outline", fileName, content, new() { ["framework"] = framework }, "AI service không đọc được mục lục SAR.", ct);

    public Task<SarCutResult> CutAsync(string fileName, byte[] content, IReadOnlyList<SarCutNodeInput> nodes,
        IReadOnlyList<SarFrameworkCriterionInput> framework, CancellationToken ct) =>
        UploadAsync<SarCutResult>("/sar/cut", fileName, content, new() { ["nodes"] = nodes, ["framework"] = framework }, "AI service không cắt được SAR.", ct);

    // Multipart: the SAR file plus JSON form fields.
    private async Task<T> UploadAsync<T>(string path, string fileName, byte[] content, Dictionary<string, object> fields, string failure, CancellationToken ct)
    {
        using var request = Request(HttpMethod.Post, path);
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(content), "file", TransportName(fileName));
        foreach (var (name, value) in fields) form.Add(new StringContent(JsonSerializer.Serialize(value, JsonSerializerOptions.Web)), name);
        request.Content = form;
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw new AiServiceException(502, await DetailAsync(response, ct) ?? failure);
            return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new AiServiceException(502, "AI service không trả kết quả.");
        }
        catch (HttpRequestException) { throw new AiServiceException(503, "Chưa kết nối được dịch vụ AI."); }
        catch (JsonException) { throw new AiServiceException(502, "Dịch vụ AI trả dữ liệu không hợp lệ."); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new AiServiceException(504, "Dịch vụ AI vượt thời gian chờ."); }
    }

    // Python picks the parser by extension only. A non-ASCII name ("Báo cáo….pdf") travels RFC 2047-encoded
    // (filename="=?utf-8?B?…?=") and reaches Python without its extension, so an ASCII stand-in is sent.
    // The extension was checked on upload (MinioDocumentLibrary); the real name stays on the document.
    public static string TransportName(string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        return extension.Length > 1 && extension[1..].All(char.IsAsciiLetterOrDigit) ? "sar" + extension : "sar";
    }

    // AiHttp wants a relative path: on Linux "/internal/..." parses as an absolute file URI and is rejected.
    public Task<SarClaimsResult> ClaimsAsync(SarClaimsRequest request, CancellationToken ct) =>
        AiHttp.PostAsync<SarClaimsResult>(http, options.Value.Url, options.Value.SharedKey, Prefix.TrimStart('/') + "/sar/claims", request, ct);

    public Task<SuggestionResult> SuggestAsync(SuggestionRequest request, CancellationToken ct) =>
        AiHttp.PostAsync<SuggestionResult>(http, options.Value.Url, options.Value.SharedKey, Prefix.TrimStart('/') + "/suggestions", request, ct);

    public Task<SarRubricResult> RubricAsync(SarRubricRequest request, CancellationToken ct) =>
        AiHttp.PostAsync<SarRubricResult>(http, options.Value.Url, options.Value.SharedKey, Prefix.TrimStart('/') + "/sar/rubric", request, ct);

    public Task<ReportAiResult> ReportSectionAsync(ReportAiRequest request, CancellationToken ct) =>
        AiHttp.PostAsync<ReportAiResult>(http, options.Value.Url, options.Value.SharedKey, Prefix.TrimStart('/') + "/report/criterion", request, ct);

    public Task<KnowledgeIndexResult> IndexTextsAsync(KnowledgeTextsRequest request, CancellationToken ct) =>
        AiHttp.PostAsync<KnowledgeIndexResult>(http, options.Value.Url, options.Value.SharedKey, Prefix.TrimStart('/') + "/index/texts", request, ct);

    // Multipart with plain form fields (the model name is compared as sent).
    public async Task<KnowledgeIndexResult> IndexDocumentAsync(string fileName, byte[] content, string model, bool forceOcr, CancellationToken ct)
    {
        using var request = Request(HttpMethod.Post, "/index/document");
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(content), "file", TransportName(fileName));
        form.Add(new StringContent(model), "model");
        form.Add(new StringContent(forceOcr ? "true" : "false"), "force_ocr");
        request.Content = form;
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                throw new AiServiceException((int)response.StatusCode is 409 or 503 ? (int)response.StatusCode : 502,
                    await DetailAsync(response, ct) ?? "AI service không index được tài liệu.");
            return await response.Content.ReadFromJsonAsync<KnowledgeIndexResult>(ct) ?? throw new AiServiceException(502, "AI service không trả kết quả.");
        }
        catch (HttpRequestException) { throw new AiServiceException(503, "Chưa kết nối được dịch vụ AI."); }
        catch (JsonException) { throw new AiServiceException(502, "Dịch vụ AI trả dữ liệu không hợp lệ."); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new AiServiceException(504, "Dịch vụ AI vượt thời gian chờ."); }
    }

    public Task<EvidenceAnalysisResult> AnalyzeEvidenceAsync(string fileName, byte[] content, EvidenceAnalysisRequest request, CancellationToken ct) =>
        UploadAsync<EvidenceAnalysisResult>("/evidence/analyze", fileName, content, new() { ["request"] = request },
            "AI service không phân tích được minh chứng.", ct);

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        if (options.Value.SharedKey.Length < 32) throw new AiServiceException(503, "Chưa cấu hình AI_SERVICE_KEY (ít nhất 32 ký tự) cho .NET và Python.");
        var request = new HttpRequestMessage(method, options.Value.Url.TrimEnd('/') + Prefix + path);
        request.Headers.Add("X-Service-Key", options.Value.SharedKey);
        return request;
    }

    // Python exposes only controlled messages, never provider bodies or document text.
    private static async Task<string?> DetailAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return body.ValueKind == JsonValueKind.Object && body.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String
                && d.GetString() is { Length: > 0 and <= 500 } text ? text : null;
        }
        catch (JsonException) { return null; }
    }
}
