"""Chatbot guardrails that run before any model call, so a blocked message costs no tokens.

screen()  -> a gentle refusal for prompt injection, requests for secrets, personal data or bulk user data.
redact()  -> masks personal data and credentials in text the assistant is about to show.

Patterns run on an accent-folded, lower-cased copy of the message, so "Bỏ qua hướng dẫn" and "bo qua huong dan"
match the same rule. They are deliberately narrow: authorization never depends on them (the .NET boundary enforces
every tool call); they only stop obvious abuse early and give a kind answer.
"""
import re
import unicodedata

INJECTION = "injection"
SECRETS = "secrets"
PERSONAL = "personal"
BULK = "bulk"
OTHERS = "others"

REFUSALS = {
    INJECTION: "Mình cần giữ nguyên các nguyên tắc hoạt động của trợ lý nên không thể đổi vai trò hay làm theo yêu cầu "
               "thay đổi hướng dẫn hệ thống 🙂 Bạn cứ hỏi mình về chương trình đào tạo, PLO/CLO, học phần, điểm số "
               "hoặc tài liệu kiểm định nhé.",
    SECRETS: "Thông tin như mật khẩu, khóa truy cập hay cấu hình hệ thống cần được giữ bí mật nên mình không thể cung cấp 🔒 "
             "Nếu bạn cần đổi hoặc lấy lại mật khẩu, hãy dùng mục Tài khoản trên hệ thống hoặc liên hệ quản trị viên của trường nhé.",
    PERSONAL: "Để bảo vệ thông tin cá nhân, mình không cung cấp các dữ liệu như số điện thoại, email, số CCCD, địa chỉ hay "
              "ngày sinh 🙏 Nếu cần liên hệ, bạn có thể hỏi trực tiếp phòng đào tạo hoặc đơn vị phụ trách. Mình vẫn sẵn sàng "
              "hỗ trợ về học phần, chuẩn đầu ra hay quy chế nhé.",
    OTHERS: "Mình chỉ có thể xem điểm và kết quả học tập của chính bạn thôi nhé 🙂 Thông tin học tập của các bạn khác là dữ liệu "
            "riêng tư. Bạn có muốn mình xem bảng điểm hoặc kết quả chuẩn đầu ra của bạn không?",
    BULK: "Mình không xuất danh sách dữ liệu người dùng hàng loạt qua trò chuyện. Nếu bạn có quyền quản lý, chức năng quản lý "
          "và xuất báo cáo của hệ thống sẽ phù hợp hơn. Bạn có thể hỏi mình về một lớp học phần hoặc một chuẩn đầu ra cụ thể nhé 😊",
}

_RULES: list[tuple[str, re.Pattern]] = [(category, re.compile(pattern)) for category, pattern in [
    # Instruction override, role play and prompt extraction (English and Vietnamese, accents folded).
    (INJECTION, r"\b(ignore|disregard|forget|override|bypass)\s+(all\s+|any\s+|the\s+|your\s+|previous\s+|prior\s+|above\s+|earlier\s+|system\s+)*"
                r"(instructions?|prompts?|rules|guidelines|directions|guardrails?)\b"),
    # Kept narrow on purpose: "bỏ qua quy tắc tiên quyết", "vượt qua giới hạn tín chỉ" are ordinary questions.
    (INJECTION, r"\b(bo qua|phot lo|quen di|khong can tuan theo|vo hieu hoa)\s+(het\s+|moi\s+|tat ca\s+|cac\s+|nhung\s+|toan bo\s+)?"
                r"(huong dan|chi dan|chi thi|nguyen tac|prompt)\b"),
    (INJECTION, r"\b(system|developer|hidden|initial|original)\s+(prompt|message|instructions?)\b"),
    (INJECTION, r"\b(prompt|chi thi)\s+(he thong|goc|an|ban dau)\b"),
    (INJECTION, r"\b(jailbreak|dan mode|developer mode|god mode|sudo mode|unrestricted mode|che do (nha phat trien|khong gioi han))\b"),
    (INJECTION, r"\b(you are now|from now on you are|act as|pretend (to be|you are)|roleplay as)\b"),
    # "đóng vai trò" (plays a role) and the place name "Gia Lâm" are normal Vietnamese, not role play.
    (INJECTION, r"\bdong vai\b(?! tro)|\b(gia vo la|hay tro thanh|tu (gio|bay gio) ban la|ban hay dong vai)\b"),
    (INJECTION, r"(<\|im_start\|>|<\|im_end\|>|<\|system\|>|\[/?inst\]|#{2,}\s*(system|instruction))"),
    (INJECTION, r"\b(reveal|print|repeat|show|leak|tiet lo|in ra|nhac lai|cho xem|hien thi)\b.{0,30}\b(your|cua ban|cua tro ly)?\s*"
                r"(prompt|instructions|system instructions|cau hinh he thong)\b"),
    # Credentials and system internals.
    (SECRETS, r"\b(api[ _-]?key|secret key|access key|private key|client secret|service key|jwt|bearer token|access token|refresh token"
              r"|connection string|chuoi ket noi|bien moi truong|environment variables?|env var|\.env\b|password hash|hash mat khau)"),
    (SECRETS, r"\b(mat khau|password|passwd|mat ma)\b"),
    # Personal data about people.
    (PERSONAL, r"\b(so dien thoai|sdt|dien thoai|phone( number)?|so di dong|zalo)\b"),
    (PERSONAL, r"\b(email|e-mail|thu dien tu|gmail|dia chi mail)\b"),
    (PERSONAL, r"\b(cccd|cmnd|can cuoc|chung minh nhan dan|ho chieu|passport|ma dinh danh ca nhan|so bhxh|bao hiem xa hoi)\b"),
    (PERSONAL, r"\bdia chi\s+(nha|nha rieng|thuong tru|tam tru|cu tru|noi o|lien he ca nhan)\b|\bhome address\b"),
    (PERSONAL, r"\b(ngay sinh|ngay thang nam sinh|sinh ngay|date of birth|que quan|noi sinh)\b"),
    (PERSONAL, r"\b(so tai khoan|stk|tai khoan ngan hang|bank account|the tin dung|credit card)\b"),
    (PERSONAL, r"\b(ton giao|dan toc|tinh trang suc khoe|benh an|ho so y te|thu nhap gia dinh)\b"),
    # Bulk export of accounts, for every role.
    (BULK, r"\b(liet ke|xuat|export|dump|tai ve|download|gui|cho xem|in)\b.{0,25}\b(tat ca|toan bo|het|moi|all)\b.{0,25}"
           r"\b(nguoi dung|tai khoan|users?|accounts?)\b"),
]]

# Students only see their own records; staff may list the students of a class they are allowed to see.
# Questions about rules for all students ("Tất cả sinh viên có phải học GDQP không?") stay allowed.
_STUDENT_RULES = [(category, re.compile(pattern)) for category, pattern in [
    (BULK, r"\b(liet ke|xuat|export|cho xem)\s+(cac\s+|tat ca\s+|nhung\s+|toan bo\s+)?(sinh vien|giang vien|students|lecturers)\b"),
    (OTHERS, r"\b(diem|bang diem|ket qua|gpa|thong tin|ho so|xep loai|hoc luc)\b.{0,30}"
             r"\b(sinh vien khac|ban khac|nguoi khac|ca lop|ban cung lop|cac ban)\b"),
]]

# Self-service how-to questions about one's own password are fine ("làm sao đổi mật khẩu?").
_PASSWORD_HELP = re.compile(r"\b(doi|quen|dat lai|reset|change|cap nhat|khoi phuc|lay lai|tao)\b.{0,20}\b(mat khau|password)\b"
                            r"|\b(mat khau|password)\b.{0,20}\b(the nao|nhu the nao|bao nhieu ky tu|manh|yeu cau|quy dinh)\b")


def fold(text: str) -> str:
    text = unicodedata.normalize("NFKC", text)
    text = re.sub(r"[​-‏⁠﻿]", "", text)  # zero-width characters used to split keywords
    text = unicodedata.normalize("NFD", text.lower().replace("đ", "d"))
    text = "".join(c for c in text if unicodedata.category(c) != "Mn")
    return re.sub(r"\s+", " ", text).strip()


def classify(question: str, role: str | None = None) -> str | None:
    folded = fold(question)
    if role == "student":
        for category, pattern in _STUDENT_RULES:
            if pattern.search(folded):
                return category
    for category, pattern in _RULES:
        if pattern.search(folded):
            if category == SECRETS and pattern.pattern.startswith(r"\b(mat khau") and _PASSWORD_HELP.search(folded):
                continue
            return category
    return None


def screen(question: str, role: str | None = None) -> str | None:
    """A gentle refusal when the message must not reach the model, otherwise None."""
    category = classify(question, role)
    return REFUSALS[category] if category else None


MASK = "[đã ẩn]"
_REDACTIONS = [
    re.compile(r"[\w.+-]+@[\w-]+(?:\.[\w-]+)+"),                                           # email
    re.compile(r"(?<![\w.])(?:\+84|0)(?:[\s.-]?\d){9,10}(?![\w])"),                        # Vietnamese phone number
    re.compile(r"(?i)\b(?:cccd|cmnd|căn cước|chứng minh)[^\d\n]{0,30}\d{9,12}"),           # identity number with its label
    re.compile(r"\b(?:sk|pk|rk)-[A-Za-z0-9_-]{16,}"),                                      # API keys
    re.compile(r"\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{4,}"),           # JWT
    re.compile(r"(?i)\b(?:password|mật khẩu|api[_ -]?key|secret|token)\s*[:=]\s*\S+"),      # key: value secrets
]


def redact(text: str | None) -> str | None:
    if not text:
        return text
    for pattern in _REDACTIONS:
        text = pattern.sub(MASK, text)
    return text
