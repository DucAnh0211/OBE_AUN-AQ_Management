using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Application;

// ai_usage: one row per successful LLM-backed call of the SV4 AI service.
public interface IAiUsageRepository
{
    // Saved on its own, so a later failure of the caller does not lose what was spent.
    Task RecordAsync(AiUsageRecord record, CancellationToken ct);

    Task<IReadOnlyList<AiUsageSummary>> SummaryAsync(long accreditationId, long? sarId, CancellationToken ct);
}
