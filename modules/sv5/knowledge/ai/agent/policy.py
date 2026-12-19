"""Role → tools, mirrored from ChatRolePolicy.cs. Used only to describe tools in prompts and to skip calls
the .NET boundary would refuse anyway; .NET remains the only place that enforces access."""

CURRICULUM_TOOLS = ("programs", "versions", "courses", "plos", "clos", "course_plo", "clo_plo")
ROLE_TOOLS = {
    "admin": CURRICULUM_TOOLS + ("offerings", "offering_grades", "outcome_summary", "student_transcript"),
    "school_admin": CURRICULUM_TOOLS + ("offerings", "offering_grades", "outcome_summary", "student_transcript"),
    "lecturer": CURRICULUM_TOOLS + ("offerings", "offering_grades", "outcome_summary"),
    "student": CURRICULUM_TOOLS + ("my_transcript", "my_outcomes", "my_offerings"),
}
# Unknown or missing roles get the narrowest set.
DEFAULT_ROLE = "student"

TOOL_DOCS = {
    "programs": "programs: danh mục CTĐT trong phạm vi quyền; search tìm mã/tên, page phân trang. Mỗi CTĐT có universityCode, universityName.",
    "versions": "versions: cần programId từ programs; trả trạng thái draft/finalized, isCurrent và versionId.",
    "courses": "courses: cần versionId; search tìm mã/tên học phần, trả courseId (id học phần TRONG PHIÊN BẢN), tín chỉ, học kỳ.",
    "plos": "plos: cần versionId; search tìm mã/nội dung PLO.",
    "clos": "clos: cần versionId, courseId; search tìm mã/nội dung CLO.",
    "course_plo": "course_plo: cần versionId, courseId; trả mapping học phần–PLO.",
    "clo_plo": "clo_plo: cần versionId, courseId, cloId lấy từ clos; trả mapping CLO–PLO.",
    "offerings": "offerings: danh sách lớp học phần (offeringId, versionId, courseId, mã lớp, học kỳ academicPeriod, sĩ số, trạng thái điểm). "
                 "Lọc tùy chọn: versionId, period (ví dụ 2025-2026/HK1), search (mã lớp/mã/tên học phần).",
    "offering_grades": "offering_grades: cần versionId, offeringId lấy từ offerings; điểm tổng kết từng sinh viên của lớp học phần; search lọc mã/tên sinh viên.",
    "outcome_summary": "outcome_summary: cần versionId (+ offeringId, courseId, period tùy chọn); tỷ lệ đạt CLO/PLO của nhóm, ngưỡng và cảnh báo dữ liệu.",
    "student_transcript": "student_transcript: search là mã sinh viên; trả bảng điểm và GPA. Nếu nhiều sinh viên khớp sẽ trả candidates để hỏi lại.",
    "my_transcript": "my_transcript: bảng điểm đã công bố của chính sinh viên đang đăng nhập; không nhận ID sinh viên khác.",
    "my_offerings": "my_offerings: lớp học phần sinh viên đã tự đăng ký (offeringId, mã lớp, học phần, học kỳ, giảng viên, trạng thái điểm, kết quả đã công bố). "
                    "Có offeringId: chi tiết lớp gồm cơ cấu điểm (đầu điểm, trọng số, CLO được đánh giá, điểm từng đầu điểm khi đã công bố) và CLO → PLO. "
                    "Lọc tùy chọn: period, search.",
    "my_outcomes": "my_outcomes: kết quả CLO/PLO của chính sinh viên (điểm, ngưỡng, trạng thái achieved/not_achieved/insufficient_data, "
                   "các học phần đóng góp cho từng PLO). versionId/courseId/period tùy chọn (mặc định CTĐT của sinh viên).",
}

ROLE_CONTEXT = {
    "admin": "Người dùng là QUẢN TRỊ: được tra cứu mọi dữ liệu nghiệp vụ của trường đang chọn qua tool (CTĐT, học phần, lớp học phần, "
             "điểm, kết quả chuẩn đầu ra, bảng điểm một sinh viên theo mã, mọi tài liệu).",
    "school_admin": "Người dùng là QUẢN TRỊ TRƯỜNG: được tra cứu mọi dữ liệu nghiệp vụ của trường mình qua tool (CTĐT, học phần, lớp học phần, "
                    "điểm, kết quả chuẩn đầu ra, bảng điểm một sinh viên theo mã, mọi tài liệu).",
    "lecturer": "Người dùng là GIẢNG VIÊN: được hỏi mọi tài liệu/quy định chung của trường; dữ liệu CTĐT, học phần, CLO/PLO của các học phần "
                "có lớp mình được phân công; điểm và kết quả chuẩn đầu ra CHỈ của các lớp học phần mình phụ trách. "
                "Câu hỏi về học phần mình không dạy, lớp của giảng viên khác, hồ sơ/bảng điểm toàn khóa của sinh viên: từ chối nhẹ nhàng và gợi ý "
                "hỏi về lớp học phần của chính mình.",
    "student": "Người dùng là SINH VIÊN: được hỏi mọi thông tin của các lớp học phần mình đã đăng ký (my_offerings: giảng viên, cơ cấu điểm, "
               "CLO/PLO, điểm đã công bố), điểm, kết quả CLO/PLO và chương trình đào tạo của CHÍNH MÌNH, cùng quy chế/tài liệu "
               "chung của trường. Có thể tư vấn kế hoạch học tập để đạt CLO/PLO của học phần đang học dựa trên my_offerings, my_outcomes và my_transcript. "
               "Hỏi điểm/thông tin của sinh viên khác, điểm cả lớp, dữ liệu quản trị hay của giảng viên: từ chối nhẹ nhàng, "
               "nói rõ chỉ xem được dữ liệu của chính bạn và gợi ý câu hỏi phù hợp.",
}


def normalize(role: str | None) -> str:
    return role if role in ROLE_TOOLS else DEFAULT_ROLE


def allowed(role: str | None, tool: str) -> bool:
    return tool in ROLE_TOOLS[normalize(role)]


def denial(role: str | None) -> str:
    return {
        "student": "Tài khoản sinh viên chỉ tra cứu được điểm, kết quả chuẩn đầu ra, các lớp học phần đã đăng ký và chương trình đào tạo của chính bạn.",
        "lecturer": "Giảng viên chỉ tra cứu được dữ liệu của các lớp học phần mình được phân công.",
    }.get(normalize(role), "Công cụ tra cứu này chưa được hỗ trợ cho tài khoản của bạn.")
