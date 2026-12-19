using System.Diagnostics;
using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.Modules.Curriculum.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Application;

// AI self-assessment report of an accreditation round (AUN-QA): the AI drafts each criterion from the dossier's evidence and the
// programme's own figures; a school admin edits, rates and approves every criterion, then approves and exports the report.
// Reading follows the dossier (staff who may read the programme); every change needs a school admin, like the evidence store.
public sealed class SelfAssessmentService(
    EvidenceService evidence,
    IEvidenceRepository evidenceRepository,
    ISelfAssessmentRepository reports,
    IGapRepository gaps,
    GapService gapService,
    ISarRepository sars,
    ISarPipeline pipeline,
    CurriculumService curriculum,
    ICurriculumReportSource curriculumSource,
    AcademicService academics,
    IOutcomeAnalyticsService outcomes,
    IAiUsageRepository usage,
    ISelfAssessmentExporter exporter,
    ICurrentUser user)
{
    // Evidence offered to the model for one criterion; the dossier's best-linked records first.
    private const int MaxEvidence = 45;
    private const int MaxClaims = 40;

    public async Task<IReadOnlyList<SelfAssessmentSummary>> ListAsync(long accreditationId, CancellationToken ct)
    {
        await evidence.ReadableRoundAsync(accreditationId, ct);
        return await reports.ListAsync(accreditationId, ct);
    }

    public async Task<SelfAssessmentReportResponse> GetAsync(long accreditationId, long reportId, CancellationToken ct)
    {
        var round = await evidence.ReadableRoundAsync(accreditationId, ct);
        return await ResponseAsync(round, await Find(accreditationId, reportId, false, ct), ct);
    }

    public async Task<SelfAssessmentReportResponse> CreateAsync(long accreditationId, CreateSelfAssessmentRequest request, CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        var program = await curriculum.GetProgramAsync(round.ProgramId, ct);
        var versionId = request.VersionId ?? program.CurrentVersionId
            ?? throw Invalid("versionId", "CTĐT chưa có phiên bản hiện hành: hãy chọn phiên bản CTĐT.");
        var version = await curriculum.GetProgramVersionAsync(versionId, ct);
        if (version.ProgramId != round.ProgramId) throw Invalid("versionId", "Phiên bản phải thuộc CTĐT của đợt kiểm định.");
        var title = SelfAssessmentRules.Clean(request.Title ?? "");
        if (title.Length > SelfAssessmentRules.MaxTitle) throw Invalid("title", "Tên báo cáo tối đa 200 ký tự.");
        if (title.Length == 0) title = $"Báo cáo tự đánh giá {program.Code} theo {round.Framework.Code} {round.Framework.Version} ({DateTime.UtcNow.AddHours(7):dd/MM/yyyy})";

        var source = await curriculumSource.ReadAsync(versionId, ct) ?? throw new AccreditationNotFoundException("Không đọc được dữ liệu CTĐT của phiên bản này.");
        var coverage = await academics.CoverageAsync(versionId, ct);
        var (snapshot, note) = await LatestSnapshotAsync(versionId, ct);
        var facts = SelfAssessmentFacts.Build(source, coverage, snapshot, note);
        var criteria = await gaps.CriteriaAsync(round.FrameworkId, ct);
        if (criteria.Count == 0) throw new AccreditationConflictException("framework_empty", "Bộ tiêu chuẩn của đợt kiểm định chưa có tiêu chuẩn nào.");

        var now = DateTime.UtcNow;
        var report = new SelfAssessmentReport
        {
            AccreditationId = accreditationId, VersionId = versionId, Title = title, Status = SelfAssessmentRules.ReportStatuses.Draft,
            Facts = SelfAssessmentRules.Write(facts), CreatedBy = user.UserId, CreatedAt = now, UpdatedAt = now,
        };
        foreach (var criterion in criteria)
            report.Sections.Add(new SelfAssessmentSection { CriterionId = criterion.Id, DisplayOrder = criterion.DisplayOrder,
                Status = SelfAssessmentRules.SectionStatuses.Pending, UpdatedAt = now });
        var id = await reports.AddAsync(report, ct);
        return await ResponseAsync(round, await Find(accreditationId, id, false, ct), ct);
    }

    public async Task DeleteAsync(long accreditationId, long reportId, CancellationToken ct)
    {
        await evidence.WritableRoundAsync(accreditationId, ct);
        var report = await Find(accreditationId, reportId, true, ct);
        if (report.Status == SelfAssessmentRules.ReportStatuses.Approved)
            throw new AccreditationConflictException("report_approved", "Báo cáo đã phê duyệt: mở lại trước khi xóa.");
        await reports.DeleteAsync(report, ct);
    }

    // Costs an LLM call. A draft the model returns replaces the section's text (an approved section must be reopened first).
    public async Task<SelfAssessmentReportResponse> GenerateAsync(long accreditationId, long reportId, long sectionId, CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        var report = await Find(accreditationId, reportId, true, ct);
        var section = Editable(report, sectionId);

        var gap = await gapService.ReportAsync(accreditationId, ct);
        var criterion = gap.Criteria.SingleOrDefault(c => c.Id == section.CriterionId)
            ?? throw new AccreditationNotFoundException("Tiêu chuẩn không thuộc bộ AUN-QA của đợt kiểm định.");
        if (criterion.Requirements.Count == 0) throw new AccreditationConflictException("criterion_empty", "Tiêu chuẩn này chưa có tiêu chí để đánh giá.");
        var requirementCode = criterion.Requirements.ToDictionary(r => r.Id, r => r.Code);
        var checkpoints = (await sars.CheckpointsAsync(round.FrameworkId, ct)).Where(c => requirementCode.ContainsKey(c.RequirementId))
            .GroupBy(c => c.RequirementId).ToDictionary(g => g.Key, g => g.OrderBy(c => c.Ordinal).Select(c => c.Text).Take(12).ToArray());

        // Accepted SAR claims: how the school describes itself, given as context, never as a source.
        var sarId = await gaps.LatestReadySarAsync(accreditationId, ct);
        var claimRequirement = new Dictionary<long, string>();
        var claimTexts = new List<string>();
        if (sarId is long sar)
            foreach (var requirement in criterion.Requirements)
                foreach (var claim in await sars.ClaimsAsync(sar, requirement.Id, EvidenceCodes.ClaimStatuses.Accepted, ct))
                {
                    claimRequirement.TryAdd(claim.Id, requirement.Code);
                    if (claimTexts.Count < MaxClaims) claimTexts.Add(SelfAssessmentRules.Cut(SelfAssessmentRules.Clean(claim.Text), 600));
                }

        var store = (await evidenceRepository.SearchAsync(accreditationId,
            new EvidenceSearchFilter(Kind: EvidenceCodes.Kinds.Real, Status: EvidenceCodes.Statuses.Active), 1, 500, ct)).Items;
        var candidates = store.Select(e =>
        {
            var direct = e.RequirementLinks.Where(l => requirementCode.ContainsKey(l.RequirementId)).ToArray();
            var viaClaims = e.ClaimLinks.Select(l => claimRequirement.GetValueOrDefault(l.ClaimId)).OfType<string>();
            var codes = direct.Select(l => requirementCode[l.RequirementId]).Concat(viaClaims).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            // Confirmed direct links first, then unconfirmed or via a claim, then programme-wide LMS data.
            var rank = direct.Any(l => l.Confirmed) ? 0 : codes.Length > 0 ? 1 : e.Kind == EvidenceCodes.Kinds.LmsData ? 2 : 3;
            return (Evidence: e, Codes: codes, Rank: rank);
        }).Where(x => x.Rank < 3).OrderBy(x => x.Rank).ThenBy(x => x.Evidence.Code ?? "~", StringComparer.Ordinal).ThenBy(x => x.Evidence.Id)
            .Take(MaxEvidence).ToArray();

        var evidenceSources = candidates.Select(x => new ReportSource(SelfAssessmentRules.EvidenceRef(x.Evidence.Id), Title(x.Evidence.Code, x.Evidence.Title),
            x.Evidence.Kind, x.Evidence.Id)).ToArray();
        var facts = SelfAssessmentRules.ReadList<ReportFact>(report.Facts);
        var program = await curriculum.GetProgramAsync(round.ProgramId, ct);
        var request = new ReportAiRequest(SelfAssessmentRules.Cut(program.Name, 300), SelfAssessmentRules.Cut($"{round.Framework.Code} {round.Framework.Version}", 60),
            criterion.Code, SelfAssessmentRules.Cut(criterion.Title, 300),
            criterion.Requirements.Select(r => new ReportAiRequirement(r.Code, SelfAssessmentRules.Cut(r.Statement, 2000), r.Status,
                checkpoints.GetValueOrDefault(r.Id) ?? [])).ToArray(),
            [.. candidates.Select(x => new ReportAiSource(SelfAssessmentRules.EvidenceRef(x.Evidence.Id), Title(x.Evidence.Code, x.Evidence.Title), x.Evidence.Kind,
                    Detail(x.Evidence), x.Codes)),
                .. facts.Select(f => new ReportAiSource(f.Ref, SelfAssessmentRules.Cut(f.Group, 300), "fact", SelfAssessmentRules.Cut(f.Text, 2000), []))],
            claimTexts);

        var configuration = await pipeline.ConfigurationAsync(ct);
        if (!configuration.ClaimsConfigured) throw new AccreditationAiException(503, configuration.Error ?? "Chưa cấu hình LLM cho báo cáo tự đánh giá.");
        ReportAiResult result;
        var watch = Stopwatch.StartNew();
        try { result = await pipeline.ReportSectionAsync(request, ct); }
        catch (AiServiceException e) { await FailAsync(section, e.Message, ct); throw new AccreditationAiException(e.StatusCode, e.Message); }
        watch.Stop();
        var spent = SarResults.Usage(result.Usage);
        await usage.RecordAsync(new AiUsageRecord { AccreditationId = accreditationId, SarId = sarId, Operation = EvidenceCodes.AiOperations.Report,
            Model = SarResults.Cut(result.Model ?? "", 120), PromptVersion = SarResults.Cut(result.PromptVersion ?? "", 60),
            InputTokens = spent.InputTokens, OutputTokens = spent.OutputTokens, Calls = spent.Calls,
            DurationMs = (int)Math.Min(int.MaxValue, watch.ElapsedMilliseconds), CreatedBy = user.UserId, CreatedAt = DateTime.UtcNow }, ct);

        var offered = request.Sources.Select(s => s.Ref).ToHashSet(StringComparer.Ordinal);
        ReportContent content; int rating; string? rationale;
        try { (content, rating, rationale) = SelfAssessmentRules.FromAi(result, offered); }
        catch (AccreditationAiException e) { await FailAsync(section, e.Message, ct); throw; }

        var now = DateTime.UtcNow;
        var cited = SelfAssessmentRules.All(content).SelectMany(s => s.Refs).ToHashSet(StringComparer.Ordinal);
        section.Content = SelfAssessmentRules.Write(content);
        section.Sources = SelfAssessmentRules.Write(evidenceSources.Where(s => cited.Contains(s.Ref)).ToArray());
        section.SuggestedRating = rating;
        section.Rating = null;
        section.RatingRationale = rationale;
        section.Model = SarResults.Cut(result.Model ?? "", 120);
        section.PromptVersion = SarResults.Cut(result.PromptVersion ?? "", 60);
        section.DroppedRefs = Math.Clamp(result.Dropped, 0, 10_000);
        section.Error = null;
        section.Status = SelfAssessmentRules.SectionStatuses.Generated;
        section.GeneratedAt = now;
        Touch(report, section, now);
        await reports.SaveAsync(ct);
        return await ResponseAsync(round, await Find(accreditationId, reportId, false, ct), ct);
    }

    public async Task<SelfAssessmentReportResponse> UpdateSectionAsync(long accreditationId, long reportId, long sectionId, UpdateReportSectionRequest request,
        CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        var report = await Find(accreditationId, reportId, true, ct);
        var section = Editable(report, sectionId);
        Revision(section, request.Revision);
        if (SelfAssessmentRules.CheckRating(request.Rating) is string ratingError) throw Invalid("rating", ratingError);
        var rationale = SelfAssessmentRules.Clean(request.RatingRationale ?? "");
        if (rationale.Length > SelfAssessmentRules.MaxRationale) throw Invalid("ratingRationale", "Lý do tối đa 1.000 ký tự.");
        var content = new ReportContent(SelfAssessmentRules.Parse(request.Situation), SelfAssessmentRules.Parse(request.Strengths),
            SelfAssessmentRules.Parse(request.Weaknesses), SelfAssessmentRules.Parse(request.Improvements), SelfAssessmentRules.ParseLines(request.MissingEvidence));

        // A person may cite any evidence of the round and any figure of the report; a reference to nothing is refused.
        var facts = SelfAssessmentRules.ReadList<ReportFact>(report.Facts).Select(f => f.Ref);
        var sources = SelfAssessmentRules.ReadList<ReportSource>(section.Sources).ToDictionary(s => s.Ref, StringComparer.Ordinal);
        var asked = SelfAssessmentRules.All(content).SelectMany(s => s.Refs).Select(SelfAssessmentRules.EvidenceIdOf).OfType<long>()
            .Where(id => !sources.ContainsKey(SelfAssessmentRules.EvidenceRef(id))).Distinct().ToArray();
        foreach (var (id, found) in await reports.EvidenceAsync(accreditationId, asked, ct))
            sources[SelfAssessmentRules.EvidenceRef(id)] = new ReportSource(SelfAssessmentRules.EvidenceRef(id), Title(found.Code, found.Title), found.Kind, id);
        var unknown = SelfAssessmentRules.UnknownRefs(content, sources.Keys.Concat(facts).ToHashSet(StringComparer.Ordinal));
        if (unknown.Count > 0) throw Invalid("content", $"Không tìm thấy nguồn {string.Join(", ", unknown)} trong hồ sơ hoặc số liệu của báo cáo.");

        var cited = SelfAssessmentRules.All(content).SelectMany(s => s.Refs).ToHashSet(StringComparer.Ordinal);
        var now = DateTime.UtcNow;
        section.Content = SelfAssessmentRules.Write(content);
        section.Sources = SelfAssessmentRules.Write(sources.Values.Where(s => cited.Contains(s.Ref)).OrderBy(s => s.EvidenceId).ToArray());
        section.Rating = request.Rating;
        section.RatingRationale = rationale.Length == 0 ? null : rationale;
        section.Status = SelfAssessmentRules.SectionStatuses.Edited;
        section.Error = null;
        Touch(report, section, now);
        await reports.SaveAsync(ct);
        return await ResponseAsync(round, await Find(accreditationId, reportId, false, ct), ct);
    }

    public async Task<SelfAssessmentReportResponse> ApproveSectionAsync(long accreditationId, long reportId, long sectionId, ReportRevisionRequest request,
        CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        var report = await Find(accreditationId, reportId, true, ct);
        var section = Section(report, sectionId);
        Draft(report);
        Revision(section, request.Revision);
        if (SelfAssessmentRules.CanApproveSection(section.Status, SelfAssessmentRules.ReadContent(section.Content), section.Rating) is string problem)
            throw new AccreditationConflictException("section_not_ready", problem);
        var now = DateTime.UtcNow;
        section.Status = SelfAssessmentRules.SectionStatuses.Approved;
        section.ApprovedBy = user.UserId;
        section.ApprovedAt = now;
        Touch(report, section, now);
        await reports.SaveAsync(ct);
        return await ResponseAsync(round, await Find(accreditationId, reportId, false, ct), ct);
    }

    public async Task<SelfAssessmentReportResponse> ReopenSectionAsync(long accreditationId, long reportId, long sectionId, ReportRevisionRequest request,
        CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        var report = await Find(accreditationId, reportId, true, ct);
        var section = Section(report, sectionId);
        Draft(report);
        Revision(section, request.Revision);
        if (section.Status != SelfAssessmentRules.SectionStatuses.Approved) throw new AccreditationConflictException("section_not_approved", "Tiêu chuẩn này chưa được duyệt.");
        section.Status = SelfAssessmentRules.SectionStatuses.Edited;
        section.ApprovedBy = null;
        section.ApprovedAt = null;
        Touch(report, section, DateTime.UtcNow);
        await reports.SaveAsync(ct);
        return await ResponseAsync(round, await Find(accreditationId, reportId, false, ct), ct);
    }

    public async Task<SelfAssessmentReportResponse> ApproveAsync(long accreditationId, long reportId, CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        var report = await Find(accreditationId, reportId, true, ct);
        Draft(report);
        if (SelfAssessmentRules.CanApproveReport(report.Sections.Select(s => s.Status)) is string problem)
            throw new AccreditationConflictException("report_not_ready", problem);
        var now = DateTime.UtcNow;
        report.Status = SelfAssessmentRules.ReportStatuses.Approved;
        report.ApprovedBy = user.UserId;
        report.ApprovedAt = now;
        report.UpdatedAt = now;
        await reports.SaveAsync(ct);
        return await ResponseAsync(round, await Find(accreditationId, reportId, false, ct), ct);
    }

    public async Task<SelfAssessmentReportResponse> ReopenAsync(long accreditationId, long reportId, CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        var report = await Find(accreditationId, reportId, true, ct);
        if (report.Status != SelfAssessmentRules.ReportStatuses.Approved) throw new AccreditationConflictException("report_not_approved", "Báo cáo chưa được phê duyệt.");
        report.Status = SelfAssessmentRules.ReportStatuses.Draft;
        report.ApprovedBy = null;
        report.ApprovedAt = null;
        report.UpdatedAt = DateTime.UtcNow;
        await reports.SaveAsync(ct);
        return await ResponseAsync(round, await Find(accreditationId, reportId, false, ct), ct);
    }

    public async Task<(string FileName, string ContentType, byte[] Content)> ExportAsync(long accreditationId, long reportId, string? format, CancellationToken ct)
    {
        var kind = format?.Trim().ToLowerInvariant();
        if (kind is not ("docx" or "pdf")) throw Invalid("format", "Chọn định dạng docx hoặc pdf.");
        var response = await GetAsync(accreditationId, reportId, ct);
        var name = $"bao-cao-tu-danh-gia-{response.ProgramCode.ToLowerInvariant()}-{response.Id}.{kind}";
        return kind == "docx"
            ? (name, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", exporter.Docx(response))
            : (name, "application/pdf", exporter.Pdf(response));
    }

    // The approved report becomes a document of the evidence store (and of the knowledge base, like any uploaded evidence).
    public async Task<SelfAssessmentReportResponse> SaveAsEvidenceAsync(long accreditationId, long reportId, CancellationToken ct)
    {
        var round = await evidence.WritableRoundAsync(accreditationId, ct);
        var response = await GetAsync(accreditationId, reportId, ct);
        if (response.Status != SelfAssessmentRules.ReportStatuses.Approved)
            throw new AccreditationConflictException("report_not_approved", "Chỉ lưu vào kho minh chứng sau khi báo cáo được phê duyệt.");
        if (response.EvidenceId != null) throw new AccreditationConflictException("report_saved", "Báo cáo này đã được lưu vào kho minh chứng.");
        var file = exporter.Docx(response);
        var saved = await evidence.UploadDocumentAsync(accreditationId, new EvidenceUpload(SelfAssessmentRules.Cut(response.Title, EvidenceRules.MaxTitle), null,
            $"Báo cáo tự đánh giá do AI hỗ trợ soạn, đã được phê duyệt ngày {response.ApprovedAt?.AddHours(7):dd/MM/yyyy}. "
            + $"Mức tự đánh giá trung bình {response.AverageRating?.ToString("0.##") ?? "—"}/7.",
            $"bao-cao-tu-danh-gia-{response.Id}.docx", file, []), ct);
        var report = await Find(accreditationId, reportId, true, ct);
        report.EvidenceId = saved.Id;
        report.UpdatedAt = DateTime.UtcNow;
        await reports.SaveAsync(ct);
        return await ResponseAsync(round, await Find(accreditationId, reportId, false, ct), ct);
    }

    private async Task<(OutcomeSnapshotResponse?, string?)> LatestSnapshotAsync(long versionId, CancellationToken ct)
    {
        try
        {
            var snapshot = await outcomes.LatestAsync(new OutcomeScope(versionId), ct);
            if (snapshot is null) return (null, "hãy tạo snapshot ở trang Kết quả CLO/PLO để báo cáo có số liệu đạt chuẩn đầu ra");
            if (snapshot.Result.Status is "preview" or "no_data") return (null, "snapshot gần nhất chưa có dữ liệu điểm đã công bố");
            return (snapshot, null);
        }
        catch (CurriculumConflictException) { return (null, "snapshot gần nhất đã cũ so với dữ liệu điểm hiện tại"); }
    }

    private async Task FailAsync(SelfAssessmentSection section, string message, CancellationToken ct)
    {
        if (section.Content is null) section.Status = SelfAssessmentRules.SectionStatuses.Failed;
        section.Error = SelfAssessmentRules.Cut(message, 2000);
        section.UpdatedAt = DateTime.UtcNow;
        section.Revision++;
        try { await reports.SaveAsync(ct); } catch (AccreditationConflictException) { }
    }

    private async Task<SelfAssessmentReportResponse> ResponseAsync(ProgramAccreditation round, SelfAssessmentReport report, CancellationToken ct)
    {
        var program = await curriculum.GetProgramAsync(round.ProgramId, ct);
        var criteria = (await gaps.CriteriaAsync(round.FrameworkId, ct)).ToDictionary(c => c.Id);
        var sections = report.Sections.Select(s =>
        {
            var content = SelfAssessmentRules.ReadContent(s.Content);
            var criterion = criteria.GetValueOrDefault(s.CriterionId);
            return new SelfAssessmentSectionResponse(s.Id, s.CriterionId, criterion?.Code ?? "?", criterion?.Title ?? "Tiêu chuẩn đã bị xóa", s.DisplayOrder, s.Status,
                content, SelfAssessmentRules.ReadList<ReportSource>(s.Sources), SelfAssessmentRules.Unsupported(content), s.SuggestedRating, s.Rating,
                s.RatingRationale, s.Model, s.PromptVersion, s.DroppedRefs, s.Error, s.GeneratedAt, s.UpdatedAt, s.ApprovedAt, s.Revision);
        }).ToArray();
        return new SelfAssessmentReportResponse(report.Id, report.AccreditationId, report.Title, report.Status, report.VersionId, program.Code, program.Name,
            round.Framework.Code, round.Framework.Version, report.CreatedAt, report.CreatedBy, report.UpdatedAt, report.ApprovedAt, report.ApprovedBy,
            report.EvidenceId, SelfAssessmentRules.Average(sections.Select(s => s.Rating)), SelfAssessmentRules.ReadList<ReportFact>(report.Facts), sections);
    }

    private async Task<SelfAssessmentReport> Find(long accreditationId, long reportId, bool tracking, CancellationToken ct) =>
        await reports.FindAsync(accreditationId, reportId, tracking, ct) ?? throw new AccreditationNotFoundException("Không tìm thấy báo cáo tự đánh giá.");

    private static SelfAssessmentSection Section(SelfAssessmentReport report, long sectionId) =>
        report.Sections.SingleOrDefault(s => s.Id == sectionId) ?? throw new AccreditationNotFoundException("Không tìm thấy tiêu chuẩn trong báo cáo.");

    private static void Draft(SelfAssessmentReport report)
    {
        if (report.Status != SelfAssessmentRules.ReportStatuses.Draft)
            throw new AccreditationConflictException("report_approved", "Báo cáo đã phê duyệt: mở lại để chỉnh sửa.");
    }

    private static SelfAssessmentSection Editable(SelfAssessmentReport report, long sectionId)
    {
        Draft(report);
        var section = Section(report, sectionId);
        if (section.Status == SelfAssessmentRules.SectionStatuses.Approved)
            throw new AccreditationConflictException("section_approved", "Tiêu chuẩn đã được duyệt: bỏ duyệt trước khi sửa hoặc soạn lại.");
        return section;
    }

    private static void Revision(SelfAssessmentSection section, int revision)
    {
        if (section.Revision != revision)
            throw new AccreditationConflictException("report_section_changed", "Tiêu chuẩn này vừa được cập nhật. Hãy tải lại rồi sửa tiếp.");
    }

    private void Touch(SelfAssessmentReport report, SelfAssessmentSection section, DateTime now)
    {
        section.UpdatedBy = user.UserId;
        section.UpdatedAt = now;
        section.Revision++;
        report.UpdatedAt = now;
    }

    private static string Title(string? code, string title) => SelfAssessmentRules.Cut(code is { Length: > 0 } ? $"{code} – {title}" : title, 300);

    private static string? Detail(Evidence e)
    {
        if (e.Kind == EvidenceCodes.Kinds.LmsData) return SelfAssessmentFacts.Digest(e.LmsSource, e.Payload);
        var summary = e.Summary ?? e.AiSummary;
        var type = e.DocType ?? e.AiDocType;
        var text = string.Join(" ", new[] { type is null ? null : $"Loại: {type}.", summary }.OfType<string>());
        return text.Length == 0 ? null : SelfAssessmentRules.Cut(SelfAssessmentRules.Clean(text), 900);
    }

    private static AccreditationValidationException Invalid(string field, string message) =>
        new("Yêu cầu báo cáo tự đánh giá không hợp lệ.", new Dictionary<string, string[]> { [field] = [message] });
}

// DOCX / PDF of a self-assessment report.
public interface ISelfAssessmentExporter
{
    byte[] Docx(SelfAssessmentReportResponse report);

    byte[] Pdf(SelfAssessmentReportResponse report);
}
