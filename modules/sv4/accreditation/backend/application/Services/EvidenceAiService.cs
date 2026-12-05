using System.Diagnostics;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Application;

// AI Evidence Assistant on one uploaded document ("tóm tắt", "phân loại", "gợi ý minh chứng phù hợp với tiêu chí"):
// the model's summary and document type are stored apart from what a person wrote, and each requirement it proposes
// becomes an unconfirmed edge (source llm, with its reason) until a reviewer confirms it.
public sealed class EvidenceAiService(
    EvidenceService evidence,
    IEvidenceRepository repository,
    IDocumentLibrary documents,
    ISarRepository sars,
    ISarPipeline pipeline,
    IAiUsageRepository usage,
    ICurrentUser user)
{
    // What the AI service can read; images (JPG, PNG, WebP) have no text for the model.
    private static readonly string[] Readable = [".pdf", ".docx", ".txt", ".md"];

    public async Task<EvidenceResponse> AnalyzeAsync(long accreditationId, long id, CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        var item = await repository.FindAsync(accreditationId, id, false, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy minh chứng.");
        if (!EvidenceRules.IsLive(item))
            throw new AccreditationConflictException("evidence_not_live", "Minh chứng đã bị thay thế hoặc vô hiệu hóa, không phân tích được.");
        if (item.Kind != EvidenceCodes.Kinds.Document || item.DocumentId is not Guid documentId)
            throw new AccreditationConflictException("evidence_not_document", "AI chỉ phân tích minh chứng là tài liệu được tải lên.");
        var document = await documents.FindAsync(documentId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy file minh chứng.");
        if (document.DisabledAt != null) throw new DocumentException(410, "File minh chứng đã bị vô hiệu hóa.");

        if (!Readable.Contains(Path.GetExtension(document.FileName).ToLowerInvariant()))
        {
            await StoreAsync(accreditationId, id, e =>
            {
                e.AiStatus = EvidenceCodes.EvidenceAiStatuses.Skipped;
                e.AiError = "Ảnh không có chữ để AI đọc. Hãy nhập tóm tắt và loại tài liệu bằng tay.";
            }, ct);
            return await evidence.GetAsync(accreditationId, id, ct);
        }

        var configuration = await pipeline.ConfigurationAsync(ct);
        if (!configuration.ClaimsConfigured)
            throw new AccreditationAiException(503, configuration.Error ?? "Chưa cấu hình LLM cho trợ lý minh chứng.");
        var framework = await sars.FrameworkAsync(round.FrameworkId, ct);
        var content = await documents.ReadAsync(documentId, ct);
        SarResults.EvidenceAnalysis analysis;
        var watch = Stopwatch.StartNew();
        EvidenceAnalysisResult result;
        try
        {
            result = await pipeline.AnalyzeEvidenceAsync(document.FileName, content,
                new EvidenceAnalysisRequest(item.Title, framework.Select(r => new SarRequirementInput(r.RequirementCode, r.Statement)).ToArray()), ct);
            analysis = SarResults.CheckEvidenceAnalysis(result, framework.Select(r => r.RequirementCode).ToHashSet(StringComparer.Ordinal));
        }
        catch (AiServiceException e)
        {
            await StoreAsync(accreditationId, id, x =>
            {
                x.AiStatus = EvidenceCodes.EvidenceAiStatuses.Failed;
                x.AiError = SarResults.Cut(e.Message, 2000);
            }, ct);
            throw new AccreditationAiException(e.StatusCode, e.Message);
        }
        watch.Stop();

        var byCode = framework.ToDictionary(r => r.RequirementCode, r => r.RequirementId);
        var proposed = analysis.Requirements.ToDictionary(r => byCode[r.Code], r => r.Reason);
        await StoreAsync(accreditationId, id, e =>
        {
            var now = DateTime.UtcNow;
            e.AiStatus = EvidenceCodes.EvidenceAiStatuses.Done;
            e.AiSummary = analysis.Summary;
            e.AiDocType = analysis.DocType;
            e.AiError = result.Truncated ? $"Tài liệu dài ({result.Characters:N0} ký tự); AI chỉ đọc phần đầu." : null;
            e.AiModel = SarResults.Cut(analysis.Model, 120);
            e.AiPromptVersion = SarResults.Cut(analysis.PromptVersion, 60);
            e.AiAnalyzedAt = now;
            // The previous run's proposals nobody confirmed are replaced by this run's; confirmed and manual edges stay.
            foreach (var stale in e.RequirementLinks.Where(l => l.Source == EvidenceCodes.LinkSources.Llm && !l.Confirmed && !proposed.ContainsKey(l.RequirementId)).ToArray())
                e.RequirementLinks.Remove(stale);
            foreach (var (requirementId, reason) in proposed)
            {
                var link = e.RequirementLinks.SingleOrDefault(l => l.RequirementId == requirementId);
                if (link is null)
                    e.RequirementLinks.Add(new RequirementEvidenceLink { RequirementId = requirementId, Source = EvidenceCodes.LinkSources.Llm,
                        Confirmed = false, Reason = reason, CreatedAt = now });
                else if (link.Source == EvidenceCodes.LinkSources.Llm && !link.Confirmed) link.Reason = reason;
            }
        }, ct);
        var spent = SarResults.Usage(result.Usage);
        await usage.RecordAsync(new AiUsageRecord { AccreditationId = accreditationId, EvidenceId = id, Operation = EvidenceCodes.AiOperations.Evidence,
            Model = SarResults.Cut(analysis.Model, 120), PromptVersion = SarResults.Cut(analysis.PromptVersion, 60), InputTokens = spent.InputTokens,
            OutputTokens = spent.OutputTokens, Calls = spent.Calls, DurationMs = (int)Math.Min(int.MaxValue, watch.ElapsedMilliseconds),
            CreatedBy = user.UserId, CreatedAt = DateTime.UtcNow }, ct);
        return await evidence.GetAsync(accreditationId, id, ct);
    }

    private Task StoreAsync(long accreditationId, long id, Action<Evidence> change, CancellationToken ct) =>
        repository.WriteAsync(async () =>
        {
            var e = await repository.FindAsync(accreditationId, id, true, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy minh chứng.");
            change(e);
            e.UpdatedAt = DateTime.UtcNow;
            return true;
        }, ct);
}
