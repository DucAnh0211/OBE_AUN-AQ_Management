using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ObeAunQa.Modules.Curriculum.Application;
using ObeAunQa.Modules.Identity;
using ObeAunQa.Modules.Identity.Infrastructure;
using ObeAunQa.Modules.Knowledge.Application;
using ObeAunQa.SharedKernel;
namespace ObeAunQa.Modules.Knowledge.Infrastructure;

/// <summary>
/// Read-only database tools of the chatbot. Each call runs as the thread owner, is checked against
/// <see cref="ChatRolePolicy"/>, reuses the curriculum services' own access checks and is stripped of personal
/// fields (<see cref="ChatPrivacy"/>) before it is hashed and handed to the model.
/// </summary>
public sealed class CurriculumChatSource(CurriculumService curriculum, IIdentityRepository users, HttpCurrentUser currentUser,
    IAccessControlService access, StudentDirectoryService students, IStudentDirectoryRepository studentRecords,
    AcademicService academics, IOutcomeAnalyticsService outcomes, ChatAcademicScope scope, CourseRegistrationService registrations) : ICurriculumChatSource
{
    private const int PageSize = 25;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<CurriculumToolResult> ReadAsync(long ownerId, CurriculumToolRequest query, CancellationToken ct)
    {
        if (query is null || query.Page is < 1 or > 1000 || query.Search?.Length > 100 || query.Period?.Length > 20
            || query.ProgramId <= 0 || query.VersionId <= 0 || query.CourseId <= 0 || query.CloId <= 0 || query.OfferingId <= 0)
            throw new KnowledgeException(400, "Tham số tra cứu không hợp lệ.");
        var user = await users.FindByIdAsync(ownerId, ct);
        if (user is null || user.Status != "active" || user.MustChangePassword || !ChatRolePolicy.IsSupportedRole(user.Role))
            throw new KnowledgeException(403, "Tài khoản không còn quyền sử dụng công cụ tra cứu.");
        if (!ChatRolePolicy.CanUseTool(user.Role, query.Tool)) throw new KnowledgeException(403, ChatRolePolicy.ToolDenied(user.Role));
        using var execution = currentUser.ExecuteAs(user.Id, user.Role, user.UniversityId ?? currentUser.UniversityId);

        var lecturer = user.Role == SystemRoles.Lecturer;
        var isAdmin = SystemRoles.IsAdmin(user.Role);
        HashSet<long>? lecturerCourses = lecturer ? await scope.LecturerCoursesAsync(user.Id, ct) : null;
        (HashSet<long> Programs, HashSet<long> Versions) lecturerPrograms = lecturer ? await scope.ContainingAsync(lecturerCourses!, ct) : ([], []);

        object data;
        string title, url;
        bool Match(string value) => string.IsNullOrWhiteSpace(query.Search) || value.Contains(query.Search.Trim(), StringComparison.OrdinalIgnoreCase);
        object Page<T>(IEnumerable<T> rows)
        {
            var all = rows.ToArray();
            return new { items = all.Skip((query.Page - 1) * PageSize).Take(PageSize), page = query.Page, pageSize = PageSize, totalItems = all.Length, hasMore = query.Page * PageSize < all.Length };
        }
        void RequireLecturerVersion(long versionId)
        {
            if (lecturer && !lecturerPrograms.Versions.Contains(versionId)) throw new KnowledgeException(403, ChatRolePolicy.ToolDenied(user.Role));
        }
        void RequireLecturerCourse(long courseId)
        {
            if (lecturer && !lecturerCourses!.Contains(courseId)) throw new KnowledgeException(403, ChatRolePolicy.ToolDenied(user.Role));
        }

        switch (query.Tool)
        {
            case "my_transcript":
                data = await students.MyTranscriptAsync(ct); title = "Bảng điểm cá nhân đã công bố"; url = "/me/transcript";
                break;
            case "my_outcomes":
                (data, title) = await MyOutcomesAsync(user.Id, query, ct); url = "/me/transcript";
                break;
            case "my_offerings":
                (data, title, url) = await MyOfferingsAsync(query, ct);
                break;
            case "student_transcript":
                (data, title, url) = await StudentTranscriptAsync(query, ct);
                break;
            case "offerings":
                if (query.VersionId is long offeringVersion && !await access.CanReadVersionAsync(offeringVersion, ct)) throw Denied();
                data = await scope.OfferingsAsync(isAdmin ? null : user.Id, query.VersionId, query.Period, query.Search, query.Page, ct);
                title = lecturer ? "Lớp học phần tôi phụ trách" : "Danh sách lớp học phần";
                url = query.VersionId is long listedVersion ? $"/curriculum/versions/{listedVersion}/offerings" : "/curriculum";
                break;
            case "offering_grades":
            {
                if (query.VersionId is not long versionId || query.OfferingId is not long offeringId)
                    throw new KnowledgeException(400, "Cần xác định lớp học phần (dùng công cụ offerings) trước khi xem điểm.");
                // CourseAccessAsync admits admins and lecturers assigned to the offering only.
                var offering = await academics.CourseAccessAsync(versionId, offeringId, false, ct);
                var rows = await academics.StudentsAsync(versionId, offeringId, query.Page, query.Search, ct);
                data = new
                {
                    offering = new { offering.Id, offering.Code, offering.GroupName, offering.AcademicPeriod, offering.SubjectCode, offering.SubjectName, offering.Credits, offering.GradeStatus },
                    items = rows.Items.Select(e => new { e.StudentCode, e.FullName, e.AttemptKind, e.GradedComponents, e.TotalScore, e.LetterGrade, e.GradePoint, e.Passed, e.SpecialMark, e.Published }),
                    page = rows.Page, pageSize = rows.PageSize, totalItems = rows.TotalItems, hasMore = rows.Page * rows.PageSize < rows.TotalItems,
                };
                title = $"Điểm lớp học phần {offering.Code} · {offering.SubjectCode} {offering.SubjectName} · {offering.AcademicPeriod}";
                url = $"/curriculum/versions/{versionId}/offerings/{offeringId}/students";
                break;
            }
            case "outcome_summary":
            {
                if (query.VersionId is not long versionId) throw new KnowledgeException(400, "Cần xác định phiên bản CTĐT trước khi xem kết quả chuẩn đầu ra.");
                if (lecturer && query.OfferingId is null) throw new KnowledgeException(400, "Giảng viên xem kết quả chuẩn đầu ra theo từng lớp học phần mình phụ trách; hãy chọn lớp học phần trước.");
                if (query.CourseId is long summaryCourse) RequireLecturerCourse(summaryCourse);
                var summary = await outcomes.SummaryAsync(new OutcomeScope(versionId, query.OfferingId, query.CourseId, query.Period), ct);
                var courseOfClo = summary.Courses.SelectMany(c => c.Clos.Select(clo => (clo.Id, Course: c.Code))).ToDictionary(x => x.Id, x => x.Course);
                data = new
                {
                    summary.Status,
                    policy = new { summary.Policy.CloThreshold, summary.Policy.PloThreshold, summary.Policy.GroupTargetRate, summary.Policy.RetakePolicy },
                    courses = summary.Courses.Select(c => new { c.Id, c.Code, c.Name, c.Credits }),
                    plos = summary.Plos,
                    clos = summary.Clos.Select(c => new { course = courseOfClo.GetValueOrDefault(c.OutcomeId), clo = c }).Take(200),
                    issues = summary.Issues.Take(20),
                };
                title = "Kết quả đạt chuẩn đầu ra" + (query.OfferingId is long o ? $" · lớp học phần #{o}" : $" · CTĐT phiên bản #{versionId}");
                url = $"/curriculum/versions/{versionId}/outcome-dashboard";
                break;
            }
            case "programs":
            {
                var allowed = (await access.GetReadableProgramIdsAsync(ct)).ToHashSet();
                var programs = new List<ProgramResponse>();
                for (var page = 1; ; page++)
                {
                    var batch = await curriculum.GetProgramsAsync(page, 100, query.Search, false, ct);
                    programs.AddRange(batch.Items.Where(p => (isAdmin || allowed.Contains(p.Id)) && (!lecturer || lecturerPrograms.Programs.Contains(p.Id))));
                    if (page >= batch.TotalPages) break;
                }
                data = Page(programs.OrderBy(p => p.Id)); title = "Danh mục chương trình đào tạo"; url = "/curriculum";
                break;
            }
            case "versions":
            {
                if (query.ProgramId is not long programId || !await access.CanReadProgramAsync(programId, ct)) throw Denied();
                var versions = new List<ProgramVersionResponse>();
                foreach (var v in await curriculum.GetProgramVersionsAsync(programId, false, ct))
                    if (await access.CanReadVersionAsync(v.Id, ct) && (!lecturer || lecturerPrograms.Versions.Contains(v.Id)) && Match(v.VersionCode)) versions.Add(v);
                data = Page(versions.OrderBy(v => v.Id)); title = $"Phiên bản CTĐT #{programId}"; url = $"/curriculum/programs/{programId}";
                break;
            }
            default:
            {
                if (query.VersionId is not long versionId || !await access.CanReadVersionAsync(versionId, ct)) throw Denied();
                RequireLecturerVersion(versionId);
                var version = await curriculum.GetProgramVersionAsync(versionId, ct);
                if (version.ArchivedAt is not null) throw new KnowledgeException(410, "Phiên bản đã được lưu trữ.");
                title = $"CTĐT {version.VersionCode} · {version.Status} · {query.Tool}";
                url = $"/curriculum/versions/{versionId}";
                switch (query.Tool)
                {
                    case "courses":
                        var allowed = (await access.GetReadableCourseIdsAsync(versionId, ct)).ToHashSet();
                        var courses = new List<ProgramCourseResponse>();
                        for (var page = 1; ; page++)
                        {
                            var batch = await curriculum.GetProgramCoursesAsync(versionId, page, 100, query.Search, null, false, ct);
                            courses.AddRange(batch.Items.Where(c => (isAdmin || allowed.Contains(c.Id)) && (!lecturer || lecturerCourses!.Contains(c.Id))));
                            if (page >= batch.TotalPages) break;
                        }
                        data = Page(courses.OrderBy(c => c.DisplayOrder).ThenBy(c => c.Id)); break;
                    case "plos":
                        data = Page((await curriculum.GetPlosAsync(versionId, ct)).Where(p => Match(p.Code + " " + p.Statement)).OrderBy(p => p.Id));
                        url += "/plos"; break;
                    case "clos": case "course_plo": case "clo_plo":
                        if (query.CourseId is not long courseId || !await access.CanReadCourseAsync(courseId, ct)) throw Denied();
                        RequireLecturerCourse(courseId);
                        var course = await curriculum.GetProgramCourseAsync(versionId, courseId, ct);
                        if (course.ArchivedAt is not null) throw new KnowledgeException(410, "Học phần đã được lưu trữ.");
                        title += $" · {course.InstitutionalCode} {course.Name}";
                        url += $"/courses/{courseId}/outcomes";
                        if (query.Tool == "clos")
                            data = Page((await curriculum.GetClosAsync(versionId, courseId, ct)).Where(c => Match(c.Code + " " + c.Statement)).OrderBy(c => c.Id));
                        else if (query.Tool == "course_plo")
                            data = Page(await curriculum.GetCoursePloMappingsAsync(versionId, courseId, ct));
                        else
                        {
                            if (query.CloId is not long cloId) throw new KnowledgeException(400, "Cần xác định CLO trước khi đọc mapping CLO–PLO.");
                            data = Page(await curriculum.GetCloPloMappingsAsync(versionId, courseId, cloId, ct));
                        }
                        break;
                    default: throw new KnowledgeException(400, "Công cụ tra cứu không được hỗ trợ.");
                }
                break;
            }
        }
        var json = ChatPrivacy.Sanitize(JsonSerializer.SerializeToElement(data, Json));
        if (json.GetRawText().Length > 50000) throw new KnowledgeException(422, "Kết quả quá dài. Hãy thu hẹp từ khóa tra cứu.");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json.GetRawText()))).ToLowerInvariant();
        return new(json, new(query, hash, title, url));
    }

    /// <summary>The signed-in student's own CLO/PLO results, with the courses that feed each PLO, for study planning.</summary>
    private async Task<(object Data, string Title)> MyOutcomesAsync(long userId, CurriculumToolRequest query, CancellationToken ct)
    {
        var me = await studentRecords.StudentByUserAsync(userId, ct)
            ?? throw new KnowledgeException(404, "Tài khoản chưa được liên kết với hồ sơ sinh viên. Bạn liên hệ phòng đào tạo nhé.");
        var versionId = query.VersionId ?? me.ProgramVersionId
            ?? throw new KnowledgeException(404, "Hồ sơ sinh viên chưa gắn với chương trình đào tạo nào.");
        // The outcome service already limits a student to their own published results.
        var result = await outcomes.ReadAsync(new OutcomeScope(versionId, null, query.CourseId, query.Period), ct);
        var courses = result.Input.Courses.ToDictionary(c => c.Id);
        var plos = result.Input.Plos.ToDictionary(p => p.Id);
        var data = new
        {
            student = new { me.StudentCode, me.FullName, me.CohortCode },
            policy = new { result.Input.Policy.CloThreshold, result.Input.Policy.PloThreshold },
            plos = result.PloStudents.Where(s => s.StudentId == me.Id).OrderBy(s => s.Code).Select(s => new
            {
                s.Code, statement = plos.GetValueOrDefault(s.OutcomeId)?.Statement, s.Score, s.Threshold, s.Status, s.Reason,
                s.ExpectedCourses, s.EvaluatedCourses,
                contributingCourses = result.Input.Courses.Where(c => c.Links.Any(l => l.PloId == s.OutcomeId))
                    .Select(c => new { c.Code, c.Name, weight = c.Links.First(l => l.PloId == s.OutcomeId).WeightCode }).Take(15),
            }),
            clos = result.CloStudents.Where(s => s.StudentId == me.Id && (query.CourseId == null || s.ProgramCourseId == query.CourseId))
                .OrderBy(s => s.ProgramCourseId).ThenBy(s => s.Code)
                .Select(s => new
                {
                    course = s.ProgramCourseId is long c && courses.TryGetValue(c, out var course) ? $"{course.Code} {course.Name}" : null,
                    s.Code, s.Score, s.Threshold, s.Status, s.Reason,
                })
                .Skip((query.Page - 1) * 60).Take(60),
        };
        return (data, "Kết quả chuẩn đầu ra của tôi");
    }

    /// <summary>School admins look a student up by code; several matches return candidates instead of guessing.</summary>
    /// <summary>
    /// Course offerings the signed-in student registered for. With offeringId: that offering's lecturers, assessment scheme,
    /// CLOs with the PLOs they serve, and component scores once published. CourseRegistrationService admits only the student's own enrollments.
    /// </summary>
    private async Task<(object Data, string Title, string Url)> MyOfferingsAsync(CurriculumToolRequest query, CancellationToken ct)
    {
        static object Offering(CourseOfferingInfo o) => new { offeringId = o.Id, versionId = o.VersionId, courseId = o.ProgramCourseId, o.Code, o.SubjectCode, o.SubjectName,
            o.Credits, o.AcademicPeriod, o.GroupName, o.GradeStatus, lecturers = o.Lecturers.Select(l => new { l.FullName, l.Role }) };
        static object Result(MyCourseOffering m) => new { m.AttemptKind, m.Published, m.FinalScore, m.LetterGrade, m.GradePoint, m.Passed, m.SpecialMark };
        if (query.OfferingId is long offeringId)
        {
            var detail = await registrations.MyOfferingAsync(offeringId, ct);
            var o = detail.Summary.Offering;
            return (new
            {
                offering = Offering(o), result = Result(detail.Summary),
                components = detail.Scheme.Components.Select(c => new { c.Code, c.Name, c.Kind, c.Weight, c.MaxScore, clos = c.Clos,
                    score = detail.Scores is null ? null : detail.Scores.GetValueOrDefault(c.Code) }),
                clos = detail.Clos,
                note = detail.Scores is null ? "Điểm từng đầu điểm chỉ hiển thị sau khi công bố." : null,
            }, $"Lớp học phần {o.Code} · {o.SubjectCode} {o.SubjectName} · {o.AcademicPeriod}", $"/me/offerings/{o.Id}");
        }
        var rows = (await registrations.MyOfferingsAsync(ct))
            .Where(m => string.IsNullOrWhiteSpace(query.Period) || m.Offering.AcademicPeriod == query.Period.Trim())
            .Where(m => string.IsNullOrWhiteSpace(query.Search) || $"{m.Offering.Code} {m.Offering.SubjectCode} {m.Offering.SubjectName}".Contains(query.Search.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var page = rows.Skip((query.Page - 1) * PageSize).Take(PageSize).Select(m => new { offering = Offering(m.Offering), result = Result(m) });
        return (new { items = page, page = query.Page, pageSize = PageSize, totalItems = rows.Length, hasMore = query.Page * PageSize < rows.Length },
            "Lớp học phần tôi đã đăng ký", "/me/offerings");
    }

    private async Task<(object Data, string Title, string Url)> StudentTranscriptAsync(CurriculumToolRequest query, CancellationToken ct)
    {
        if (currentUser.UniversityId is not long school) throw new KnowledgeException(400, "Hãy chọn trường trước khi tra cứu sinh viên.");
        if (string.IsNullOrWhiteSpace(query.Search) || query.Search.Trim().Length < 3)
            throw new KnowledgeException(400, "Cần mã sinh viên (hoặc ít nhất 3 ký tự của mã/tên) để tra cứu bảng điểm.");
        var matches = await students.StudentsAsync(school, 1, query.Search.Trim(), ct);
        var exact = matches.Items.Where(s => string.Equals(s.StudentCode, query.Search.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        var chosen = exact.Length == 1 ? exact[0] : matches.TotalItems == 1 ? matches.Items[0] : null;
        if (chosen is null)
            return (new { needsClarification = true, totalItems = matches.TotalItems,
                candidates = matches.Items.Take(10).Select(s => new { s.StudentCode, s.FullName, s.CohortCode }) }, "Sinh viên phù hợp",
                $"/curriculum/universities/{school}/students");
        return (await students.TranscriptAsync(school, chosen.Id, ct), $"Bảng điểm sinh viên {chosen.StudentCode}",
            $"/curriculum/universities/{school}/students/{chosen.Id}/transcript");
    }

    private static KnowledgeException Denied() => new(403, "Chưa xác định được dữ liệu hoặc bạn không có quyền đọc dữ liệu này.");
}
