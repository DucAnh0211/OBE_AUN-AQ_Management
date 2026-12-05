using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.Modules.Curriculum.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Application;

// UC20–UC23: evidence store of one programme accreditation round.
// School admins (and the global admin) write; lecturers of the school read; students have no access.
public sealed class EvidenceService(
    IEvidenceRepository repository,
    IDocumentLibrary documents,
    IEvidenceFileLibrary files,
    CurriculumService curriculum,
    IAccessControlService access,
    ICurrentUser user,
    KnowledgeIndexer knowledge,
    IKnowledgeIndexRepository index)
{
    public const int PageSize = 50;
    private static readonly string[] SearchStatuses = [.. EvidenceCodes.Statuses.All, "all"];

    public async Task<IReadOnlyList<EvidenceExpectationInfo>> ExpectationsAsync(long frameworkId, CancellationToken ct)
    {
        if (!await access.CanReadFrameworkAsync(frameworkId, ct)) throw new AccreditationForbiddenException("Không có quyền xem bộ tiêu chí này.");
        return await repository.ExpectationsAsync(frameworkId, ct);
    }

    public async Task<PagedResult<EvidenceResponse>> SearchAsync(long accreditationId, EvidenceSearchFilter filter, int page, CancellationToken ct)
    {
        var round = await ReadableRoundAsync(accreditationId, ct);
        var errors = new Dictionary<string, string[]>();
        var kind = Clean(filter.Kind)?.ToLowerInvariant();
        if (kind != null && kind != EvidenceCodes.Kinds.Real && !EvidenceCodes.Kinds.All.Contains(kind)) errors["kind"] = ["Loại minh chứng không hợp lệ."];
        var status = Clean(filter.Status)?.ToLowerInvariant();
        if (status != null && !SearchStatuses.Contains(status)) errors["status"] = ["Trạng thái không hợp lệ."];
        if (!EvidenceRules.TryNormalizeCode(filter.Code, out var code)) errors["code"] = ["Mã minh chứng không hợp lệ."];
        var docType = Clean(filter.DocType)?.ToLowerInvariant();
        if (docType != null && !EvidenceCodes.DocTypes.All.Contains(docType)) errors["docType"] = ["Loại tài liệu không hợp lệ."];
        var search = Clean(filter.Search);
        if (search?.Length > 200) errors["q"] = ["Từ khóa tối đa 200 ký tự."];
        if (errors.Count > 0) throw new AccreditationValidationException("Bộ lọc minh chứng không hợp lệ.", errors);
        page = Math.Clamp(page, 1, 10000);
        var (items, total) = await repository.SearchAsync(accreditationId, filter with { Kind = kind, Status = status, Code = code, Search = search, DocType = docType }, page, PageSize, ct);
        var codes = await repository.RequirementCodesAsync(round.FrameworkId, ct);
        var documentIds = items.Select(e => e.DocumentId).OfType<Guid>().Distinct().ToArray();
        var fileNames = await repository.FileNamesAsync(documentIds, ct);
        var indexed = (await index.JobsAsync(documentIds, ct)).ToDictionary(j => j.DocumentId, j => j.Status);
        return PagedResult<EvidenceResponse>.Create(items.Select(e => Response(e, codes,
            e.DocumentId is Guid d ? fileNames.GetValueOrDefault(d) : null, e.DocumentId is Guid k ? indexed.GetValueOrDefault(k) : null)).ToArray(),
            page, PageSize, total);
    }

    public async Task<EvidenceResponse> GetAsync(long accreditationId, long id, CancellationToken ct)
    {
        var round = await ReadableRoundAsync(accreditationId, ct);
        return await ResponseAsync(round, await Find(accreditationId, id, false, ct), ct);
    }

    public async Task<(SourceDocumentInfo Document, byte[] Content)> ReadOriginalAsync(long accreditationId, long id, CancellationToken ct)
    {
        await ReadableRoundAsync(accreditationId, ct);
        var evidence = await Find(accreditationId, id, false, ct);
        if (evidence.DocumentId is not Guid documentId) throw new AccreditationConflictException("evidence_has_no_file", "Minh chứng này không có file gốc.");
        var document = await documents.FindAsync(documentId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy file minh chứng.");
        if (document.DisabledAt != null) throw new DocumentException(410, "File minh chứng đã bị vô hiệu hóa.");
        return (document, await documents.ReadAsync(documentId, ct));
    }

    // Uploads the original first, then records the evidence. A file whose record cannot be written is disabled again.
    public async Task<EvidenceResponse> UploadDocumentAsync(long accreditationId, EvidenceUpload upload, CancellationToken ct)
    {
        var round = await WritableRoundAsync(accreditationId, ct);
        var errors = new Dictionary<string, string[]>();
        var title = Clean(upload.Title);
        if (title is null || title.Length > EvidenceRules.MaxTitle) errors["title"] = [$"Nhập tên minh chứng, tối đa {EvidenceRules.MaxTitle} ký tự."];
        if (!EvidenceRules.TryNormalizeCode(upload.Code, out var code)) errors["code"] = ["Mã minh chứng chỉ gồm chữ, số và . - _ /, tối đa 60 ký tự."];
        var summary = Clean(upload.Summary);
        if (summary?.Length > EvidenceRules.MaxSummary) errors["summary"] = [$"Tóm tắt tối đa {EvidenceRules.MaxSummary} ký tự."];
        var codes = await repository.RequirementCodesAsync(round.FrameworkId, ct);
        var requirementIds = upload.RequirementIds.Distinct().ToArray();
        if (requirementIds.Any(r => !codes.ContainsKey(r))) errors["requirementIds"] = ["Tiêu chí phải thuộc bộ AUN-QA của đợt kiểm định."];
        if (errors.Count > 0) throw new AccreditationValidationException("Dữ liệu minh chứng không hợp lệ.", errors);

        if (code != null) EnsureCodeFree(code, null, await repository.FindLiveByCodeAsync(accreditationId, code, ct));

        // Evidence may be a photo or a scan (JPG, PNG, WebP) as well as a text document.
        var document = await files.UploadEvidenceAsync(title!, upload.FileName, upload.Content, user.UserId, ct);
        long id;
        try
        {
            id = await repository.WriteAsync(async () =>
            {
                var now = DateTime.UtcNow;
                var evidence = new Evidence { AccreditationId = accreditationId, Title = title!, Summary = summary,
                    Kind = EvidenceCodes.Kinds.Document, Status = EvidenceCodes.Statuses.Active, DocumentId = document.Id,
                    CreatedBy = user.UserId, CreatedAt = now, UpdatedAt = now };
                foreach (var requirementId in requirementIds)
                    evidence.RequirementLinks.Add(new RequirementEvidenceLink { RequirementId = requirementId, Source = EvidenceCodes.LinkSources.Manual,
                        Confirmed = true, ConfirmedBy = user.UserId, CreatedAt = now });
                if (code != null) EnsureCodeFree(code, evidence, await repository.FindLiveByCodeAsync(accreditationId, code, ct));
                await TakeOverCodeAsync(evidence, code, now, ct);
                return evidence.Id;
            }, ct);
        }
        catch
        {
            // Nothing references the original now; keep the library free of orphans without hiding the real error.
            try { await documents.DisableAsync(document.Id, user.UserId, CancellationToken.None); } catch { }
            throw;
        }
        // Into the knowledge base at once (SV4 ingestion); a photo has no text to index. The evidence is saved either way:
        // a document that could not be queued is queued again from the knowledge base page.
        if (!document.ContentType.StartsWith("image/", StringComparison.Ordinal))
            try { await knowledge.EnqueueAsync(document.Id, KnowledgeCodes.Kinds.Evidence, ct); } catch (Exception) when (!ct.IsCancellationRequested) { }
        return await GetAsync(accreditationId, id, ct);
    }

    public async Task<EvidenceResponse> UpdateAsync(long accreditationId, long id, UpdateEvidenceRequest request, CancellationToken ct)
    {
        await WritableRoundAsync(accreditationId, ct);
        var errors = new Dictionary<string, string[]>();
        var title = Clean(request.Title);
        if (title is null || title.Length > EvidenceRules.MaxTitle) errors["title"] = [$"Nhập tên minh chứng, tối đa {EvidenceRules.MaxTitle} ký tự."];
        if (!EvidenceRules.TryNormalizeCode(request.Code, out var code)) errors["code"] = ["Mã minh chứng chỉ gồm chữ, số và . - _ /, tối đa 60 ký tự."];
        var summary = Clean(request.Summary);
        if (summary?.Length > EvidenceRules.MaxSummary) errors["summary"] = [$"Tóm tắt tối đa {EvidenceRules.MaxSummary} ký tự."];
        // null keeps the type; "" clears it.
        var docType = request.DocType?.Trim().ToLowerInvariant();
        if (docType is { Length: > 0 } && !EvidenceCodes.DocTypes.All.Contains(docType)) errors["docType"] = ["Loại tài liệu không hợp lệ."];
        if (errors.Count > 0) throw new AccreditationValidationException("Dữ liệu minh chứng không hợp lệ.", errors);
        await repository.WriteAsync(async () =>
        {
            var evidence = await LiveAsync(accreditationId, id, ct);
            var now = DateTime.UtcNow;
            evidence.Title = title!;
            evidence.Summary = summary;
            if (docType != null) evidence.DocType = docType.Length == 0 ? null : docType;
            if (code != evidence.Code)
            {
                if (code != null) EnsureCodeFree(code, evidence, await repository.FindLiveByCodeAsync(accreditationId, code, ct));
                // A real record taking the code of a temporary SAR excerpt replaces that excerpt.
                if (evidence.Kind != EvidenceCodes.Kinds.SarExcerpt) await TakeOverCodeAsync(evidence, code, now, ct);
                else evidence.Code = code;
            }
            evidence.UpdatedAt = now;
            return true;
        }, ct);
        return await GetAsync(accreditationId, id, ct);
    }

    // Evidence is never deleted: disabling keeps the history of a dossier. The uploaded original stays in the library.
    public async Task DisableAsync(long accreditationId, long id, CancellationToken ct)
    {
        await WritableRoundAsync(accreditationId, ct);
        Guid? documentId = null;
        await repository.WriteAsync(async () =>
        {
            var evidence = await Find(accreditationId, id, true, ct);
            documentId = evidence.DocumentId;
            if (evidence.Status == EvidenceCodes.Statuses.Disabled) return false;
            if (evidence.Status == EvidenceCodes.Statuses.Superseded)
                throw new AccreditationConflictException("evidence_superseded", "Minh chứng đã được thay thế, không cần vô hiệu hóa.");
            evidence.Status = EvidenceCodes.Statuses.Disabled;
            evidence.UpdatedAt = DateTime.UtcNow;
            return true;
        }, ct);
        // A revoked evidence leaves the knowledge base, so the chatbot can no longer cite it.
        if (documentId is Guid revoked) await knowledge.RevokeAsync(revoked, ct);
    }

    public async Task<EvidenceResponse> LinkRequirementAsync(long accreditationId, long id, long requirementId, CancellationToken ct)
    {
        var round = await WritableRoundAsync(accreditationId, ct);
        if (!(await repository.RequirementCodesAsync(round.FrameworkId, ct)).ContainsKey(requirementId))
            throw new AccreditationNotFoundException("Tiêu chí không thuộc bộ AUN-QA của đợt kiểm định.");
        await repository.WriteAsync(async () =>
        {
            var evidence = await LiveAsync(accreditationId, id, ct);
            var link = evidence.RequirementLinks.SingleOrDefault(l => l.RequirementId == requirementId);
            if (link == null)
                evidence.RequirementLinks.Add(new RequirementEvidenceLink { RequirementId = requirementId, Source = EvidenceCodes.LinkSources.Manual,
                    Confirmed = true, ConfirmedBy = user.UserId, CreatedAt = DateTime.UtcNow });
            else Confirm(link);
            return true;
        }, ct);
        return await GetAsync(accreditationId, id, ct);
    }

    public Task<EvidenceResponse> ConfirmRequirementAsync(long accreditationId, long id, long requirementId, CancellationToken ct) =>
        EditLinkAsync(accreditationId, id, e => Confirm(e.RequirementLinks.SingleOrDefault(l => l.RequirementId == requirementId) ?? throw MissingLink()), ct);

    public Task<EvidenceResponse> UnlinkRequirementAsync(long accreditationId, long id, long requirementId, CancellationToken ct) =>
        EditLinkAsync(accreditationId, id, e => e.RequirementLinks.Remove(e.RequirementLinks.SingleOrDefault(l => l.RequirementId == requirementId) ?? throw MissingLink()), ct);

    public async Task<EvidenceResponse> LinkClaimAsync(long accreditationId, long id, long claimId, CancellationToken ct)
    {
        await WritableRoundAsync(accreditationId, ct);
        if (!await repository.ClaimBelongsToRoundAsync(claimId, accreditationId, ct))
            throw new AccreditationNotFoundException("Không tìm thấy claim trong SAR của đợt kiểm định.");
        await repository.WriteAsync(async () =>
        {
            var evidence = await LiveAsync(accreditationId, id, ct);
            var link = evidence.ClaimLinks.SingleOrDefault(l => l.ClaimId == claimId);
            if (link == null)
                evidence.ClaimLinks.Add(new ClaimEvidenceLink { ClaimId = claimId, Source = EvidenceCodes.LinkSources.Manual,
                    Relation = evidence.Kind == EvidenceCodes.Kinds.LmsData ? EvidenceCodes.Relations.Matched : EvidenceCodes.Relations.Cited,
                    Confirmed = true, ConfirmedBy = user.UserId, CreatedAt = DateTime.UtcNow });
            else Confirm(link);
            return true;
        }, ct);
        return await GetAsync(accreditationId, id, ct);
    }

    public Task<EvidenceResponse> ConfirmClaimAsync(long accreditationId, long id, long claimId, CancellationToken ct) =>
        EditLinkAsync(accreditationId, id, e => Confirm(e.ClaimLinks.SingleOrDefault(l => l.ClaimId == claimId) ?? throw MissingLink()), ct);

    public Task<EvidenceResponse> UnlinkClaimAsync(long accreditationId, long id, long claimId, CancellationToken ct) =>
        EditLinkAsync(accreditationId, id, e =>
        {
            var link = e.ClaimLinks.SingleOrDefault(l => l.ClaimId == claimId) ?? throw MissingLink();
            // The excerpt *is* the claim's own quotation; dropping that edge would orphan it. Disable the excerpt instead.
            if (link.Relation == EvidenceCodes.Relations.Excerpt)
                throw new AccreditationConflictException("excerpt_link_fixed", "Không gỡ được liên kết giữa claim và trích dẫn SAR của chính nó.");
            e.ClaimLinks.Remove(link);
        }, ct);

    // UC22. The course must belong to a version of the programme under accreditation.
    public async Task<EvidenceResponse> LinkCourseAsync(long accreditationId, long id, long versionId, long programCourseId, CancellationToken ct)
    {
        var round = await WritableRoundAsync(accreditationId, ct);
        var version = await curriculum.GetProgramVersionAsync(versionId, ct);
        if (version.ProgramId != round.ProgramId)
            throw new AccreditationValidationException("Học phần không hợp lệ.", new Dictionary<string, string[]> { ["versionId"] = ["Phiên bản phải thuộc CTĐT của đợt kiểm định."] });
        _ = await curriculum.GetProgramCourseAsync(versionId, programCourseId, ct);
        await repository.WriteAsync(async () =>
        {
            var evidence = await LiveAsync(accreditationId, id, ct);
            if (evidence.CourseLinks.All(l => l.ProgramCourseId != programCourseId))
                evidence.CourseLinks.Add(new EvidenceCourseLink { ProgramCourseId = programCourseId, CreatedAt = DateTime.UtcNow });
            return true;
        }, ct);
        return await GetAsync(accreditationId, id, ct);
    }

    public Task<EvidenceResponse> UnlinkCourseAsync(long accreditationId, long id, long programCourseId, CancellationToken ct) =>
        EditLinkAsync(accreditationId, id, e => e.CourseLinks.Remove(e.CourseLinks.SingleOrDefault(l => l.ProgramCourseId == programCourseId) ?? throw MissingLink()), ct);

    private async Task<EvidenceResponse> EditLinkAsync(long accreditationId, long id, Action<Evidence> edit, CancellationToken ct)
    {
        await WritableRoundAsync(accreditationId, ct);
        await repository.WriteAsync(async () =>
        {
            var evidence = await LiveAsync(accreditationId, id, ct);
            edit(evidence);
            evidence.UpdatedAt = DateTime.UtcNow;
            return true;
        }, ct);
        return await GetAsync(accreditationId, id, ct);
    }

    // Adds or updates "evidence" under "code". A live temporary excerpt holding that code is superseded first,
    // so the filtered unique index on live codes never sees two holders.
    private async Task TakeOverCodeAsync(Evidence evidence, string? code, DateTime now, CancellationToken ct)
    {
        var excerpt = code == null ? null : await repository.FindLiveByCodeAsync(evidence.AccreditationId, code, ct);
        if (excerpt != null && excerpt.Id != evidence.Id)
        {
            EvidenceRules.Supersede(excerpt, evidence, now);
            await repository.SaveAsync(ct);
        }
        evidence.Code = code;
        if (evidence.Id == 0) repository.Add(evidence);
        await repository.SaveAsync(ct);
        if (excerpt != null && excerpt.Id != evidence.Id) excerpt.SupersededById = evidence.Id;
    }

    // Only a temporary SAR excerpt may give its code away, and only to a real record (document or LMS data).
    private static void EnsureCodeFree(string code, Evidence? self, Evidence? holder)
    {
        if (holder == null || self != null && holder.Id == self.Id && self.Id != 0) return;
        if (holder.Kind != EvidenceCodes.Kinds.SarExcerpt)
            throw new AccreditationConflictException("evidence_code_exists", $"Mã {code} đã thuộc minh chứng \"{holder.Title}\".");
        if (self?.Kind == EvidenceCodes.Kinds.SarExcerpt)
            throw new AccreditationConflictException("evidence_code_exists", $"Mã {code} đã thuộc một trích dẫn SAR khác.");
    }

    private void Confirm(RequirementEvidenceLink link) { link.Confirmed = true; link.ConfirmedBy = user.UserId; }
    private void Confirm(ClaimEvidenceLink link) { link.Confirmed = true; link.ConfirmedBy = user.UserId; }

    internal async Task<ProgramAccreditation> ReadableRoundAsync(long accreditationId, CancellationToken ct)
    {
        if (user.Role == SystemRoles.Student) throw new AccreditationForbiddenException("Sinh viên không truy cập kho minh chứng.");
        var round = await repository.FindRoundAsync(accreditationId, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy đợt kiểm định.");
        if (!await access.CanReadProgramAsync(round.ProgramId, ct)) throw new AccreditationForbiddenException("Không có quyền xem hồ sơ kiểm định của CTĐT này.");
        return round;
    }

    internal async Task<ProgramAccreditation> WritableRoundAsync(long accreditationId, CancellationToken ct)
    {
        var round = await ReadableRoundAsync(accreditationId, ct);
        if (!SystemRoles.IsAdmin(user.Role)) throw new AccreditationForbiddenException("Chỉ admin trường được cập nhật kho minh chứng.");
        return round;
    }

    private async Task<Evidence> Find(long accreditationId, long id, bool tracking, CancellationToken ct) =>
        await repository.FindAsync(accreditationId, id, tracking, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy minh chứng.");

    private async Task<Evidence> LiveAsync(long accreditationId, long id, CancellationToken ct)
    {
        var evidence = await Find(accreditationId, id, true, ct);
        if (!EvidenceRules.IsLive(evidence))
            throw new AccreditationConflictException("evidence_not_live", "Minh chứng đã bị thay thế hoặc vô hiệu hóa, không sửa được.");
        return evidence;
    }

    private async Task<EvidenceResponse> ResponseAsync(ProgramAccreditation round, Evidence evidence, CancellationToken ct) =>
        Response(evidence, await repository.RequirementCodesAsync(round.FrameworkId, ct),
            evidence.DocumentId is Guid d ? (await documents.FindAsync(d, ct))?.FileName : null,
            evidence.DocumentId is Guid k ? (await index.JobsAsync([k], ct)).SingleOrDefault()?.Status : null);

    private static EvidenceResponse Response(Evidence e, IReadOnlyDictionary<long, string> codes, string? fileName = null, string? knowledgeStatus = null) => new(
        e.Id, e.AccreditationId, e.Code, e.Title, e.Kind, e.Status, e.Summary, e.DocumentId, fileName, e.LmsSource, e.Sha256, e.CapturedAt,
        e.OriginClaimId, e.ExcerptText, e.Locator, e.SupersededById,
        e.RequirementLinks.OrderBy(l => codes.GetValueOrDefault(l.RequirementId), StringComparer.Ordinal)
            .Select(l => new EvidenceRequirementLinkInfo(l.RequirementId, codes.GetValueOrDefault(l.RequirementId, "?"), l.Source, l.Confirmed, l.ConfirmedBy,
                l.Reason)).ToArray(),
        e.ClaimLinks.OrderBy(l => l.ClaimId).Select(l => new EvidenceClaimLinkInfo(l.ClaimId, l.Relation, l.Source, l.Confirmed, l.ConfirmedBy)).ToArray(),
        e.CourseLinks.Select(l => l.ProgramCourseId).Order().ToArray(),
        e.CreatedBy, e.CreatedAt, e.UpdatedAt, e.DocType, e.AiStatus, e.AiSummary, e.AiDocType, e.AiError, e.AiModel, e.AiAnalyzedAt, knowledgeStatus);

    private static AccreditationNotFoundException MissingLink() => new("Không tìm thấy liên kết.");
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
