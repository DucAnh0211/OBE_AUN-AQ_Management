using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.SharedKernel;
namespace ObeAunQa.Modules.Knowledge.Application;

/// <summary>
/// What the chatbot may read for each role. .NET is the only place this is enforced; the Python agent keeps a copy
/// (agent/policy.py) only to describe the allowed tools in its prompt.
/// - School admin (admin, school_admin): every tool and document of the school.
/// - Lecturer: school-wide and staff documents; curriculum of their department or of courses they teach;
///   grades and outcome results only for course offerings they teach.
/// - Student: school-wide documents and their own personal ones; their own program, transcript, outcome results and
///   everything about the course offerings they registered for (lecturers, assessment scheme, CLO→PLO, published scores).
/// </summary>
public static class ChatRolePolicy
{
    public static readonly string[] CurriculumTools = ["programs", "versions", "courses", "plos", "clos", "course_plo", "clo_plo"];
    private static readonly HashSet<string> AdminTools = [.. CurriculumTools, "offerings", "offering_grades", "outcome_summary", "student_transcript"];
    private static readonly HashSet<string> LecturerTools = [.. CurriculumTools, "offerings", "offering_grades", "outcome_summary"];
    private static readonly HashSet<string> StudentTools = [.. CurriculumTools, "my_transcript", "my_outcomes", "my_offerings"];

    public static bool IsSupportedRole(string role) =>
        role is SystemRoles.Admin or SystemRoles.SchoolAdmin or SystemRoles.Lecturer or SystemRoles.Student;

    public static bool CanUseTool(string role, string? tool) => tool is not null && role switch
    {
        SystemRoles.Admin or SystemRoles.SchoolAdmin => AdminTools.Contains(tool),
        SystemRoles.Lecturer => LecturerTools.Contains(tool),
        SystemRoles.Student => StudentTools.Contains(tool),
        _ => false,
    };

    /// <summary>A gentle explanation the agent can pass on when a tool is outside the role.</summary>
    public static string ToolDenied(string role) => role switch
    {
        SystemRoles.Student => "Tài khoản sinh viên chỉ tra cứu được điểm, kết quả chuẩn đầu ra, các lớp học phần đã đăng ký và chương trình đào tạo của chính bạn.",
        SystemRoles.Lecturer => "Giảng viên chỉ tra cứu được dữ liệu của các lớp học phần mình được phân công.",
        _ => "Công cụ tra cứu này chưa được hỗ trợ cho tài khoản của bạn.",
    };

    public static bool CanReadDocument(string role, long userId, SourceDocumentInfo document) => role switch
    {
        SystemRoles.Admin or SystemRoles.SchoolAdmin => true,
        // Personal documents belong to one student; lecturers only get the school's shared material.
        SystemRoles.Lecturer => document.AccessScope is "school" or "staff",
        SystemRoles.Student => document.AccessScope == "school" || document.AccessScope == "personal" && document.OwnerUserId == userId,
        _ => false,
    };
}
