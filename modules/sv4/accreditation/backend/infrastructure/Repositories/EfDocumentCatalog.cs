using Microsoft.EntityFrameworkCore;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
namespace ObeAunQa.Modules.Accreditation.Infrastructure;

public sealed class EfDocumentCatalog(AccreditationDbContext db) : IDocumentCatalog
{
    public Task<IReadOnlyList<SourceDocumentInfo>> SearchAsync(string[] terms, CancellationToken ct) => SearchAsync(terms, null, ct);

    // Title/file name terms, optionally narrowed to source kinds (evidence, SAR, general document), to documents of given
    // requirements (confirmed evidence links, SAR parts) or of one accreditation round.
    public async Task<IReadOnlyList<SourceDocumentInfo>> SearchAsync(string[] terms, KnowledgeSearchFilter? filter, CancellationToken ct)
    {
        // Text documents only: evidence photos and scans are not part of the knowledge base.
        var query = db.Set<SourceDocument>().AsNoTracking().Where(x => x.DisabledAt == null && !x.ContentType.StartsWith("image/"));
        foreach (var term in terms)
            query = query.Where(x => x.Title.ToLower().Contains(term) || x.FileName.ToLower().Contains(term));
        if (filter?.SourceKinds is { Count: > 0 } kinds)
        {
            bool evidence = kinds.Contains(KnowledgeCodes.Kinds.Evidence), sar = kinds.Contains(KnowledgeCodes.Kinds.Sar),
                general = kinds.Contains(KnowledgeCodes.Kinds.Document);
            query = query.Where(x =>
                evidence && db.Evidences.Any(e => e.DocumentId == x.Id && e.Kind == EvidenceCodes.Kinds.Document)
                || sar && db.SarDocuments.Any(s => s.DocumentId == x.Id)
                || general && !db.Evidences.Any(e => e.DocumentId == x.Id) && !db.SarDocuments.Any(s => s.DocumentId == x.Id));
        }
        if (filter?.RequirementCodes is { Count: > 0 } codes)
        {
            var requirementIds = await db.AunRequirements.AsNoTracking().Where(r => codes.Contains(r.Code)).Select(r => r.Id).ToArrayAsync(ct);
            query = query.Where(x =>
                db.Evidences.Any(e => e.DocumentId == x.Id && e.RequirementLinks.Any(l => l.Confirmed && requirementIds.Contains(l.RequirementId)))
                || db.SarDocuments.Any(s => s.DocumentId == x.Id
                    && db.SarSections.Any(sec => sec.SarId == s.Id && sec.RequirementId != null && requirementIds.Contains(sec.RequirementId.Value))));
        }
        if (filter?.AccreditationId is long round)
            query = query.Where(x => db.Evidences.Any(e => e.DocumentId == x.Id && e.AccreditationId == round)
                || db.SarDocuments.Any(s => s.DocumentId == x.Id && s.AccreditationId == round));
        var rows = await query.OrderBy(x => x.Title).ThenBy(x => x.Id).Take(101).Select(x => new SourceDocumentInfo(x.Id, x.Title, x.FileName, x.ContentType,
                x.Size, x.Sha256, x.CreatedBy, x.CreatedAt, x.DisabledAt,x.AccessScope,x.OwnerUserId)).ToArrayAsync(ct);
        if (rows.Length > 100) throw new DocumentException(422, "Có hơn 100 tài liệu khớp. Hãy nhập từ khóa cụ thể hơn.");
        return rows;
    }
}
