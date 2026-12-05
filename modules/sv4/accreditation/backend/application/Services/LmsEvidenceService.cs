using System.Text.Json;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.Modules.Curriculum.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Application;

// Layer-3 evidence generated from the academic module (lms_data), linked straight to AUN requirements (layer 1 → 3)
// without going through the SAR. Reads only Curriculum's public contracts, under the caller's own permissions.
public sealed class LmsEvidenceService(
    EvidenceService evidence,
    IEvidenceRepository repository,
    CurriculumService curriculum,
    ICurriculumReportSource reports,
    AcademicService academics,
    IOutcomeReadService outcomes,
    ISarRepository sars,
    ICurrentUser user)
{
    public async Task<EvidenceResponse> GenerateAsync(long accreditationId, GenerateLmsEvidenceRequest request, CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        var entry = LmsSourceCatalog.Find(request.Source?.Trim().ToLowerInvariant());
        var errors = new Dictionary<string, string[]>();
        if (entry == null) errors["source"] = [$"Chọn một nguồn: {string.Join(", ", EvidenceCodes.LmsSources.All)}."];
        if (request.VersionId is null or < 1) errors["versionId"] = ["Chọn phiên bản CTĐT."];
        if (entry?.NeedsSnapshot == true && request.SnapshotId is null) errors["snapshotId"] = ["Nguồn này cần một snapshot CLO/PLO chính thức."];
        if (entry?.NeedsSnapshot == false && request.SnapshotId != null) errors["snapshotId"] = ["Nguồn này không dùng snapshot."];
        if (errors.Count > 0) throw new AccreditationValidationException("Yêu cầu sinh minh chứng không hợp lệ.", errors);
        var versionId = request.VersionId!.Value;
        var version = await curriculum.GetProgramVersionAsync(versionId, ct);
        if (version.ProgramId != round.ProgramId)
            throw new AccreditationValidationException("Phiên bản không hợp lệ.", new Dictionary<string, string[]> { ["versionId"] = ["Phiên bản phải thuộc CTĐT của đợt kiểm định."] });
        var source = await reports.ReadAsync(versionId, ct) ?? throw new AccreditationNotFoundException("Không đọc được dữ liệu CTĐT của phiên bản này.");

        OutcomeSnapshotResponse? snapshot = null;
        if (entry!.NeedsSnapshot)
        {
            snapshot = await outcomes.SnapshotAsync(versionId, request.SnapshotId!.Value, ct);
            // Evidence must rest on published grades and current data, not on a preview or an outdated calculation.
            if (snapshot.Stale) throw new AccreditationConflictException("snapshot_stale", "Snapshot đã cũ so với dữ liệu nguồn. Hãy tạo snapshot mới.");
            if (snapshot.Result.Status is "preview" or "no_data")
                throw new AccreditationConflictException("snapshot_not_official", "Chỉ dùng snapshot chính thức có dữ liệu làm minh chứng.");
        }

        var frozen = entry.Source switch
        {
            EvidenceCodes.LmsSources.PloCatalog => LmsPayloads.PloCatalog(source),
            EvidenceCodes.LmsSources.CloPloMatrix => LmsPayloads.CloPloMatrix(source),
            EvidenceCodes.LmsSources.CourseList => LmsPayloads.CourseList(source),
            EvidenceCodes.LmsSources.AssessmentScheme => LmsPayloads.AssessmentScheme(source, await SchemesAsync(source, versionId, ct)),
            EvidenceCodes.LmsSources.OutcomeSnapshot => LmsPayloads.OutcomeSnapshot(source, snapshot!),
            EvidenceCodes.LmsSources.GpaSummary => LmsPayloads.GpaSummary(source, snapshot!),
            _ => throw new InvalidOperationException(entry.Source),
        };
        var sourceRef = JsonSerializer.Serialize(new { versionId, snapshotId = snapshot?.Id });
        var codes = await repository.RequirementCodesAsync(round.FrameworkId, ct);
        var byCode = codes.ToDictionary(x => x.Value, x => x.Key, StringComparer.Ordinal);

        var id = await repository.WriteAsync(async () =>
        {
            var previous = (await repository.LiveLmsAsync(accreditationId, entry.Source, ct)).SingleOrDefault(e => VersionOf(e.SourceRef) == versionId);
            if (previous != null && EvidenceRules.SameContent(previous, frozen.Sha256)) return previous.Id;
            var now = DateTime.UtcNow;
            var title = $"{entry.Title} – {source.Program.Code} {source.Version.VersionCode}"
                + (snapshot == null ? "" : $" (snapshot {snapshot.CreatedAt:yyyy-MM-dd})");
            var created = new Evidence { AccreditationId = accreditationId, Kind = EvidenceCodes.Kinds.LmsData, Status = EvidenceCodes.Statuses.Active,
                Title = title.Length > EvidenceRules.MaxTitle ? title[..EvidenceRules.MaxTitle] : title,
                LmsSource = entry.Source, SourceRef = sourceRef, Payload = frozen.Json, Sha256 = frozen.Sha256, CapturedAt = now,
                CreatedBy = user.UserId, CreatedAt = now, UpdatedAt = now };
            // Direct layer 1 → 3 edges from the catalogue; a reviewer confirms them.
            foreach (var code in entry.RequirementCodes)
                if (byCode.TryGetValue(code, out var requirementId))
                    created.RequirementLinks.Add(new RequirementEvidenceLink { RequirementId = requirementId, Source = EvidenceCodes.LinkSources.LmsRule,
                        Confirmed = false, CreatedAt = now });
            if (previous != null)
            {
                EvidenceRules.Refresh(previous, created, now);
                await repository.SaveAsync(ct);
            }
            repository.Add(created);
            await repository.SaveAsync(ct);
            if (previous != null) previous.SupersededById = created.Id;
            // Claims of the round's SARs that talk about this data now point at it (layer 2 → 3), unconfirmed.
            foreach (var claim in await sars.ClaimsWithTopicAsync(accreditationId, entry.Source, ct))
                if (claim.EvidenceLinks.All(l => l.EvidenceId != created.Id))
                    claim.EvidenceLinks.Add(new ClaimEvidenceLink { EvidenceId = created.Id, Relation = EvidenceCodes.Relations.Matched,
                        Source = EvidenceCodes.LinkSources.Llm, Confirmed = false, CreatedAt = now });
            return created.Id;
        }, ct);
        return await evidence.GetAsync(accreditationId, id, ct);
    }

    public async Task<string> PayloadAsync(long accreditationId, long id, CancellationToken ct)
    {
        await evidence.ReadableRoundAsync(accreditationId, ct);
        return await repository.PayloadAsync(accreditationId, id, ct)
            ?? throw new AccreditationNotFoundException("Không có dữ liệu đóng băng cho minh chứng này.");
    }

    private async Task<IReadOnlyDictionary<long, AssessmentScheme>> SchemesAsync(CurriculumReportSnapshot source, long versionId, CancellationToken ct)
    {
        var schemes = new Dictionary<long, AssessmentScheme>();
        foreach (var course in source.Courses) schemes[course.Id] = await academics.SchemeAsync(versionId, course.Id, ct);
        return schemes;
    }

    private static long? VersionOf(string? sourceRef)
    {
        if (sourceRef == null) return null;
        using var doc = JsonDocument.Parse(sourceRef);
        return doc.RootElement.TryGetProperty("versionId", out var v) && v.TryGetInt64(out var id) ? id : null;
    }
}
