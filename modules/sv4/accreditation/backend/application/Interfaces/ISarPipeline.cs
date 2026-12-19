namespace ObeAunQa.Modules.Accreditation.Application;

// SV4 AI service: the SAR's outline with suggested AUN-QA places, the cut at the confirmed outline (rule-based, no LLM),
// and LLM claim extraction for one section.
public interface ISarPipeline
{
    Task<SarPipelineConfiguration> ConfigurationAsync(CancellationToken ct);

    Task<SarOutlineResult> OutlineAsync(string fileName, byte[] content, IReadOnlyList<SarFrameworkCriterionInput> framework, CancellationToken ct);

    Task<SarCutResult> CutAsync(string fileName, byte[] content, IReadOnlyList<SarCutNodeInput> nodes,
        IReadOnlyList<SarFrameworkCriterionInput> framework, CancellationToken ct);

    Task<SarClaimsResult> ClaimsAsync(SarClaimsRequest request, CancellationToken ct);

    // AI Evidence Assistant: evidence in the store that fits one requirement, and documents it still needs. Advisory; nothing is stored.
    Task<SuggestionResult> SuggestAsync(SuggestionRequest request, CancellationToken ct);

    // AI SAR check of one requirement against its rubric (checkpoints), each positive verdict backed by verbatim quotes.
    Task<SarRubricResult> RubricAsync(SarRubricRequest request, CancellationToken ct);

    // AI self-assessment report: the draft of one AUN-QA criterion, every factual statement tied to an offered source.
    Task<ReportAiResult> ReportSectionAsync(ReportAiRequest request, CancellationToken ct);

    // AI Evidence Assistant on one document: summary, document type and the requirements it may support.
    Task<EvidenceAnalysisResult> AnalyzeEvidenceAsync(string fileName, byte[] content, EvidenceAnalysisRequest request, CancellationToken ct);

    // Knowledge base ingestion: a document read, chunked (1,200/150) and embedded.
    Task<KnowledgeIndexResult> IndexDocumentAsync(string fileName, byte[] content, string model, bool forceOcr, CancellationToken ct);

    // Knowledge base ingestion: chunks already cut by .NET (a SAR), embedded only.
    Task<KnowledgeIndexResult> IndexTextsAsync(KnowledgeTextsRequest request, CancellationToken ct);
}
