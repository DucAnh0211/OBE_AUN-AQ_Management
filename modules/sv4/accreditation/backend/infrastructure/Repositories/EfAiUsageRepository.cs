using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

internal sealed class EfAiUsageRepository(AccreditationDbContext db) : IAiUsageRepository
{
    public async Task RecordAsync(AiUsageRecord record, CancellationToken ct)
    {
        db.AiUsage.Add(record);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AiUsageSummary>> SummaryAsync(long accreditationId, long? sarId, CancellationToken ct)
    {
        var query = db.AiUsage.AsNoTracking().Where(u => u.AccreditationId == accreditationId);
        if (sarId is long id) query = query.Where(u => u.SarId == id);
        var rows = await query.GroupBy(u => new { u.Operation, u.Model })
            .Select(g => new { g.Key.Operation, g.Key.Model, Records = g.Count(), Input = g.Sum(u => (long)u.InputTokens),
                Output = g.Sum(u => (long)u.OutputTokens), Calls = g.Sum(u => (long)u.Calls), Duration = g.Sum(u => (long)u.DurationMs) })
            .ToListAsync(ct);
        return rows.OrderBy(r => r.Operation, StringComparer.Ordinal).ThenBy(r => r.Model, StringComparer.Ordinal)
            .Select(r => new AiUsageSummary(r.Operation, r.Model, r.Records, r.Input, r.Output, r.Calls, r.Duration)).ToArray();
    }
}
