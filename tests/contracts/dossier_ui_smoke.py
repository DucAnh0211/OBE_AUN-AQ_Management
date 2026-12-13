"""Real browser against the dossier UI, using the fixture written by evidence_smoke.py (SMOKE_FIXTURE_OUT).

Needs UI_BASE (web front-end of the disposable stack) and UI_FIXTURE. Never run against the shared stack.
"""
import base64
import io
import json
import os
import re
import zipfile

from playwright.sync_api import expect, sync_playwright

f = json.load(open(os.environ["UI_FIXTURE"], encoding="utf-8"))
web = os.environ["UI_BASE"].rstrip("/")
assert not web.endswith(":8080"), "Use the disposable stack"
base = f"/accreditation/rounds/{f['accreditationId']}"
SAR_MD = """# Tiêu chuẩn 1. Kết quả học tập mong đợi
## Tiêu chí 1.1. Kết quả học tập mong đợi được xây dựng phù hợp
Chương trình công bố kết quả học tập mong đợi.
# Tiêu chuẩn 2. Cấu trúc và nội dung chương trình dạy học
## Phần 1. Tổng quan
Ghi chú chung của khoa.
## Tiêu chí 2.1. Bản mô tả chương trình đầy đủ thông tin
Bản mô tả được công bố trên website.

| Học kỳ | Số tín chỉ |
| --- | --- |
| 1 | 18 |
""".encode()
PNG = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==")
req = f["requirements"]


def docx(paragraphs: list[str], rows: list[list[str]]) -> bytes:
    """A minimal Word file: paragraphs, then one table."""
    w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"
    run = lambda text: f"<w:p><w:r><w:t>{text}</w:t></w:r></w:p>"
    table = "<w:tbl>" + "".join("<w:tr>" + "".join(f"<w:tc>{run(c)}</w:tc>" for c in r) + "</w:tr>" for r in rows) + "</w:tbl>"
    package = io.BytesIO()
    with zipfile.ZipFile(package, "w") as z:
        z.writestr("[Content_Types].xml", '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
                   '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
                   '<Default Extension="xml" ContentType="application/xml"/>'
                   '<Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>')
        z.writestr("_rels/.rels", '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" '
                   'Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>')
        z.writestr("word/document.xml", f'<w:document xmlns:w="{w}"><w:body>{"".join(run(p) for p in paragraphs)}{table}</w:body></w:document>')
    return package.getvalue()


def signin(page, email, path):
    page.goto(web + path, wait_until="domcontentloaded")
    page.get_by_label("Email", exact=True).fill(email)
    page.get_by_label("Mật khẩu", exact=True).fill(f["password"])
    page.get_by_role("button", name="Đăng nhập", exact=True).click()
    expect(page.get_by_text("Đang khôi phục phiên đăng nhập…")).to_have_count(0)


SHOTS = os.getenv("UI_SCREENSHOTS")


def shot(page, name, full=False):
    if SHOTS:
        page.screenshot(path=f"{SHOTS}/{name}.png", full_page=full)


def row(page, code):
    return page.locator("tr").filter(has=page.get_by_role("link", name=code, exact=True))


def evidence(page, title):
    return page.locator(".dossier-evlist__item").filter(has_text=title)


with sync_playwright() as p:
    browser = p.chromium.launch(headless=True)
    errors: list[str] = []

    admin = browser.new_page(viewport={"width": 1440, "height": 1000})
    admin.on("pageerror", lambda e: errors.append(str(e)))
    # Entry point 1: the Kiểm định AUN-QA tab lists every programme with its dossier, or a way to start one.
    signin(admin, f["schoolAdminEmail"], "/accreditation")
    expect(admin.get_by_text("Hồ sơ kiểm định chương trình", exact=True)).to_be_visible(timeout=20000)
    programmes = admin.locator("section[aria-labelledby='dossier-programs']")
    expect(programmes.locator("tr").filter(has_text="Software engineering").get_by_role("link", name="Mở hồ sơ")).to_be_visible()
    programmes.locator("tr").filter(has_text="Data science").get_by_role("button", name="Bắt đầu tự đánh giá").click()
    expect(admin).to_have_url(re.compile(r"/accreditation/rounds/\d+/overview$"))  # a school admin starts on the overview
    expect(admin.get_by_role("heading", name="Hồ sơ kiểm định – Data science")).to_be_visible(timeout=20000)
    # The new round is open work, not a recorded self-assessment result.
    expect(admin.get_by_text(re.compile(r"^Đang tự đánh giá từ "))).to_be_visible()
    expect(admin.get_by_text("Chưa có SAR được cắt theo mục lục", exact=False)).to_be_visible()

    # The SAR flow on screen: upload → outline read → map it to AUN-QA → confirm → the content cut by requirement.
    admin.get_by_role("link", name="SAR & claim", exact=True).click()
    admin.locator("input[type=file]").set_input_files({"name": "sar-data-science.md", "mimeType": "text/markdown", "buffer": SAR_MD})
    admin.get_by_role("button", name="Tải SAR lên", exact=True).click()
    mapping = admin.locator("section[aria-labelledby='outline-heading']")
    expect(mapping.get_by_role("heading", name="Ghép mục lục SAR với AUN-QA")).to_be_visible(timeout=60000)
    expect(mapping.get_by_text("Mục lục lấy từ các tiêu đề (Heading)", exact=False)).to_be_visible()
    expect(mapping.get_by_role("button", name="Xác nhận và cắt nội dung")).to_be_disabled()  # nothing reviewed yet
    shot(admin, "0-mapping")
    mapping.get_by_role("button", name="Chấp nhận các gợi ý tin cậy cao").click()
    expect(mapping.get_by_text("4/5 mục đã xác nhận", exact=False)).to_be_visible()  # "Phần 1. Tổng quan" is left to a person
    mapping.get_by_label("Ghép mục Phần 1. Tổng quan").select_option("none")
    expect(mapping.get_by_text("5/5 mục đã xác nhận", exact=False)).to_be_visible()
    mapping.get_by_role("button", name="Xác nhận và cắt nội dung").click()
    expect(admin.locator(".status--sar-sectioned").first).to_be_visible(timeout=60000)
    cut = admin.locator("section[aria-label='Các phần SAR theo tiêu chí']")
    expect(cut.get_by_role("link", name="2.1", exact=True)).to_be_visible()
    expect(cut.locator("tr").filter(has=admin.get_by_role("link", name="2.1", exact=True))).to_contain_text("1 bảng")

    # Entry point 2: the accreditation table of the programme links to the dossier.
    # (A full reload over plain http://ev-web drops the Secure refresh cookie, so sign in again.)
    signin(admin, f["schoolAdminEmail"], f"/curriculum/programs/{f['programId']}")
    admin.get_by_role("link", name="Hồ sơ", exact=True).first.click()
    expect(admin).to_have_url(re.compile(rf"{base}/overview$"))
    expect(admin.get_by_role("heading", name=re.compile("^Hồ sơ kiểm định"))).to_be_visible(timeout=20000)
    expect(admin.get_by_text("Mức hoàn thiện hồ sơ")).to_be_visible()
    expect(admin.get_by_role("heading", name=re.compile(r"^Tiêu chuẩn 8\."))).to_be_visible()
    expect(row(admin, "4.2").locator(".status--gap-covered")).to_be_visible()
    expect(row(admin, "4.1").locator(".status--gap-data_only")).to_be_visible()
    expect(row(admin, "7.1").locator(".status--gap-empty")).to_be_visible()
    # Rubric next to the gap status: 1.1 has the reviewer's "addressed" (evidence_smoke) plus the AI's; 7.1 has no SAR part.
    expect(row(admin, "1.1")).to_contain_text("2/3")
    expect(row(admin, "7.1")).to_contain_text("0/1")
    expect(admin.get_by_text("SAR đáp ứng rubric")).to_be_visible()
    # One tile per AUN-QA criterion above the tables; every requirement row links to its part of the SAR.
    expect(admin.locator(".dossier-standards__item")).to_have_count(8)
    expect(row(admin, "4.2").get_by_role("link", name="Đọc SAR tiêu chí 4.2")).to_have_attribute("href", re.compile(rf"{base}/read\?req={req['4.2']}$"))
    shot(admin, "1-matrix")
    admin.get_by_label("Lọc theo tình trạng").select_option("covered")
    expect(row(admin, "7.1")).to_have_count(0)
    expect(row(admin, "4.2")).to_have_count(1)
    admin.get_by_label("Lọc theo tình trạng").select_option("")

    # Requirement page: the SAR check against the rubric, claims with verbatim quotes, review, evidence and AI suggestions.
    admin.get_by_role("link", name="4.2", exact=True).click()
    expect(admin.get_by_role("heading", name=re.compile(r"^Tiêu chí 4\.2"))).to_be_visible()
    expect(admin.locator(".dossier-claim-row__text").filter(has_text="Rubric chấm bài được công bố cho sinh viên")).to_be_visible()
    # What the SAR wrote for 4.2, readable without the claims, and its checkpoints as the AI judged them.
    sar_part = admin.locator("section.dossier-criterion").filter(has=admin.get_by_role("heading", name="SAR viết cho tiêu chí này"))
    expect(sar_part).to_contain_text("Tiêu chí 4.2. Quy định đánh giá được công bố")
    rubric = sar_part.locator(".dossier-rubric")
    expect(rubric.get_by_role("heading", name="Chấm SAR theo rubric · 1/3 ý đáp ứng", exact=True)).to_be_visible()
    expect(rubric.locator(".status--finding-unclear")).to_have_count(1)
    # A quote opens the SAR at the block it was found in, with a way into the reader at that block.
    rubric.locator(".dossier-rubric__quotes").get_by_role("button").first.click()
    expect(admin.get_by_role("dialog").locator(".dossier-block--focus")).to_contain_text("Rubric chấm bài được công bố cho sinh viên")
    expect(admin.get_by_role("dialog").get_by_role("link", name="Mở trong trình đọc")).to_have_attribute("href", re.compile(r"/read\?section=\d+&block=\d+$"))
    admin.keyboard.press("Escape")
    # The reviewer decides the checkpoint the AI could not back with a quote; the AI's own verdict stays visible.
    unclear = rubric.locator(".dossier-rubric__item--unclear")
    unclear.get_by_role("combobox").select_option("missing")
    unclear.get_by_role("textbox").fill("Không thấy trong SAR")
    unclear.get_by_role("button", name="Lưu kết luận").click()
    expect(rubric.locator(".dossier-rubric__item--missing")).to_have_count(2)
    expect(rubric).to_contain_text("AI: Cần người kiểm tra")
    expect(rubric).to_contain_text("1 ý đã được người duyệt kết luận")
    sar_part.get_by_role("link", name="Đọc phần này").click()
    expect(admin.locator(".dossier-reading__text")).to_contain_text("Rubric chấm bài được công bố cho sinh viên")
    expect(admin.get_by_role("heading", name=re.compile(r"^Tiêu chí 4\.2"))).to_be_visible()
    admin.go_back()
    expect(admin.get_by_role("heading", name="SAR viết cho tiêu chí này")).to_be_visible()
    expect(admin.locator(".dossier-claim-row__text").first).to_be_visible()  # the page loads its claims again after Back
    proposed = admin.locator(".dossier-claim-row--proposed")
    for _ in range(proposed.count()):
        before = proposed.count()
        proposed.first.get_by_role("button", name=re.compile(r"^Chấp nhận claim")).click()
        expect(proposed).to_have_count(before - 1)
    expect(admin.locator(".status--claim-accepted").first).to_be_visible()
    admin.get_by_role("button", name="Gợi ý minh chứng (AI)").click()
    expect(admin.get_by_text("Biên bản rà soát cho yêu cầu 4.2")).to_be_visible(timeout=30000)
    expect(admin.get_by_text("Báo cáo khảo sát các bên liên quan")).to_be_visible()
    # Evidence already in the store that the AI found for 4.2: one click links it.
    expect(admin.get_by_role("heading", name="Có sẵn trong kho, chưa gắn với tiêu chí này")).to_be_visible()
    admin.get_by_role("button", name="Gắn vào 4.2").click()
    expect(admin.get_by_text("✓ Đã gắn")).to_be_visible()
    expect(admin.get_by_role("button", name="Gắn vào 4.2")).to_have_count(0)

    shot(admin, "2-requirement", full=True)
    # SAR tab: status, the text of a section and a table kept as a table.
    admin.get_by_role("link", name="SAR & claim", exact=True).click()
    expect(admin.locator(".status--sar-sectioned").first).to_be_visible()
    expect(admin.locator(".status--claims-done").first).to_be_visible()
    expect(admin.locator("section[aria-label='Các phần SAR theo tiêu chí']")).to_contain_text("1/3 ý đáp ứng")
    # Analyse-all on a SAR already checked: nothing to queue (unchanged input is never sent to the model twice).
    admin.get_by_role("button", name="Phân tích tất cả (AI)").click()
    admin.get_by_role("dialog").get_by_role("button", name="Phân tích", exact=True).click()
    expect(admin.get_by_text(re.compile(r"^Đã xếp hàng 0 phần cho AI"))).to_be_visible(timeout=20000)
    with admin.expect_download() as exported:
        admin.get_by_role("button", name="Tải kết quả chấm (CSV)").click()
    assert exported.value.suggested_filename.endswith("-rubric.csv"), exported.value.suggested_filename
    admin.get_by_text("Chi phí AI của đợt kiểm định").click()
    expect(admin.get_by_role("cell", name="Chấm rubric", exact=True)).to_be_visible()
    shot(admin, "3-sar")
    # SAR reader: one part at a time, evidence codes linked to the store, the original beside it, ←/→ between parts.
    admin.get_by_role("link", name="Đọc", exact=True).first.click()
    reading = admin.locator(".dossier-reading__text")
    expect(reading).to_contain_text("CTĐT công bố PLO trên website khoa")
    expect(reading.locator(".dossier-cite").first).to_have_text("[H1.01.01.01]")
    expect(reading.locator(".dossier-cite a").first).to_have_attribute("href", re.compile(r"/evidence\?code=H1\.01\.01\.01&kind=all$"))
    expect(admin.locator(".dossier-toc__item[aria-current='true'] .dossier-toc__code")).to_have_text("1.1")
    admin.get_by_role("button", name="Xem bản gốc bên cạnh").click()
    with admin.expect_download() as original:
        admin.get_by_role("button", name="Tải bản gốc").click()  # a Markdown SAR: no fixed pages to show beside the text
    assert original.value.suggested_filename.endswith(".md"), original.value.suggested_filename
    admin.get_by_role("button", name="Ẩn bản gốc").click()
    admin.keyboard.press("ArrowRight")
    expect(admin.locator(".dossier-toc__item[aria-current='true'] .dossier-toc__code")).to_have_text("1.2")
    expect(admin).to_have_url(re.compile(r"/read\?section=\d+$"))
    table = reading.locator("table.dossier-sar-table")
    expect(table.get_by_role("columnheader", name="Số học phần")).to_be_visible()
    expect(table.get_by_role("cell", name="42", exact=True)).to_be_visible()
    expect(reading.get_by_text("Bảng 1", exact=False)).to_be_visible()
    admin.get_by_role("button", name="Chữ lớn hơn").click()
    shot(admin, "3b-reader")
    admin.get_by_role("button", name="Chữ nhỏ hơn").click()
    # A citation opens the store at that code (temporary SAR excerpts included, so a code without a file shows too).
    admin.keyboard.press("ArrowLeft")
    reading.locator(".dossier-cite a").first.click()
    expect(admin).to_have_url(re.compile(r"/evidence\?code=H1\.01\.01\.01&kind=all$"))
    expect(admin.locator(".dossier-evlist__item").first).to_contain_text("H1.01.01.01")
    expect(admin.get_by_label("Mã", exact=True)).to_have_value("H1.01.01.01")
    # Evidence store: LMS data read as tables, then a real document for 7.1 (empty → data_only).
    admin.get_by_role("button", name="Xóa bộ lọc").click()
    kinds = admin.get_by_role("group", name="Loại minh chứng")
    kinds.get_by_role("button", name="Dữ liệu học vụ").click()
    expect(admin).to_have_url(re.compile(r"/evidence\?kind=lms_data$"))
    admin.locator(".dossier-evlist__item").first.get_by_role("link", name="Xem", exact=True).click()
    expect(admin.locator(".dossier-lms-table").first).to_be_visible()
    expect(admin.locator(".dossier-lms__raw .dossier-payload")).to_contain_text("lms-evidence/1")  # the JSON stays one click away
    expect(admin.locator(".dossier-lms__raw")).not_to_have_attribute("open", "")
    shot(admin, "4a-lms")
    admin.go_back()  # the filter lives in the URL
    expect(kinds.get_by_role("button", name="Dữ liệu học vụ")).to_have_attribute("aria-pressed", "true")
    admin.get_by_role("button", name="Tải minh chứng", exact=True).click()
    dialog = admin.get_by_role("dialog")
    dialog.locator("input[type=file]").set_input_files({"name": "phong-thi-nghiem.txt", "mimeType": "text/plain", "buffer": "Danh mục phòng thí nghiệm của khoa Công nghệ thông tin, cập nhật năm 2026.".encode()})
    dialog.get_by_label("Tên minh chứng").fill("Danh mục phòng thí nghiệm")
    dialog.get_by_label("Mã minh chứng (nếu có)").fill("h7.07.01.01")
    dialog.get_by_label("Gắn với tiêu chí AUN-QA").select_option([str(req["7.1"])])
    dialog.get_by_role("button", name="Tải lên", exact=True).click()
    expect(admin.get_by_role("dialog")).to_have_count(0)
    kinds.get_by_role("button", name="Tất cả", exact=True).click()
    admin.get_by_label("Mã", exact=True).fill("H7.07.01.01")
    admin.get_by_role("button", name="Tìm", exact=True).click()
    lab_row = evidence(admin, "Danh mục phòng thí nghiệm")
    expect(lab_row).to_have_count(1)
    expect(lab_row.locator(".dossier-reqchip")).to_have_text("7.1")
    # AI Evidence Assistant (school admin, row menu): the model's summary and type stay apart until a person takes them over.
    lab_row.get_by_role("button", name=re.compile("^Thao tác khác")).click()
    admin.get_by_role("menuitem", name="Trợ lý AI").click()
    assistant = admin.get_by_role("dialog")
    assistant.get_by_role("button", name="AI tóm tắt & phân loại").click()
    expect(assistant.locator(".dossier-ai-box__summary")).to_contain_text("Danh mục phòng thí nghiệm", timeout=30000)
    expect(assistant.get_by_label("Tóm tắt chính thức")).to_have_value("")
    assistant.get_by_role("button", name="Dùng tóm tắt và loại tài liệu của AI").click()
    expect(assistant.get_by_label("Loại tài liệu")).to_have_value("other")
    assistant.get_by_role("button", name="Lưu", exact=True).click()
    expect(assistant.get_by_label("Tóm tắt chính thức")).to_have_value(re.compile("Danh mục phòng thí nghiệm"))
    assistant.get_by_role("button", name="Đóng", exact=True).click()
    expect(lab_row).to_contain_text("Khác")
    # A text file reads as text on its own page.
    lab_row.get_by_role("link", name="Danh mục phòng thí nghiệm").click()
    expect(admin.locator(".dossier-doc-text")).to_contain_text("Danh mục phòng thí nghiệm của khoa Công nghệ thông tin")
    expect(admin.locator(".dossier-viewer__side")).to_contain_text("7.1")
    admin.go_back()
    # A photo as evidence, shown in place.
    admin.get_by_role("button", name="Tải minh chứng", exact=True).click()
    dialog = admin.get_by_role("dialog")
    dialog.locator("input[type=file]").set_input_files({"name": "phong-lab.png", "mimeType": "image/png", "buffer": PNG})
    dialog.get_by_label("Tên minh chứng").fill("Ảnh phòng máy tính")
    dialog.get_by_role("button", name="Tải lên", exact=True).click()
    expect(admin.get_by_role("dialog")).to_have_count(0)
    admin.get_by_label("Mã", exact=True).fill("")
    admin.get_by_role("button", name="Tìm", exact=True).click()
    photo_row = evidence(admin, "Ảnh phòng máy tính")
    expect(photo_row.locator(".dossier-evlist__meta")).to_contain_text("Ảnh")
    expect(photo_row.locator(".dossier-evicon--image")).to_have_count(1)
    shot(admin, "4-evidence")
    photo_row.get_by_role("link", name="Xem", exact=True).click()
    image = admin.get_by_role("img", name="Ảnh phòng máy tính")
    expect(image).to_be_visible()
    expect(image).to_have_js_property("complete", True)
    assert image.evaluate("img => img.naturalWidth === 1"), "photo did not render"
    admin.go_back()
    # A Word file reads in the browser, inside a sandboxed frame.
    admin.get_by_role("button", name="Tải minh chứng", exact=True).click()
    dialog = admin.get_by_role("dialog")
    dialog.locator("input[type=file]").set_input_files({"name": "bien-ban-ra-soat.docx", "buffer": docx(
        ["Biên bản rà soát chương trình đào tạo năm 2026.", "Hội đồng thống nhất cập nhật ma trận CLO–PLO."], [["Học phần", "Số CLO"], ["Lập trình", "5"]]),
        "mimeType": "application/vnd.openxmlformats-officedocument.wordprocessingml.document"})
    dialog.get_by_label("Tên minh chứng").fill("Biên bản rà soát CTĐT")
    dialog.get_by_role("button", name="Tải lên", exact=True).click()
    expect(admin.get_by_role("dialog")).to_have_count(0)
    evidence(admin, "Biên bản rà soát CTĐT").get_by_role("link", name="Xem", exact=True).click()
    frame = admin.locator("iframe.dossier-docx")
    expect(frame).to_have_attribute("sandbox", "")
    word = admin.frame_locator("iframe.dossier-docx")
    expect(word.locator("body")).to_contain_text("Hội đồng thống nhất cập nhật ma trận CLO–PLO.")
    expect(word.locator("td").filter(has_text="Lập trình")).to_have_count(1)
    shot(admin, "4b-docx")
    admin.go_back()
    admin.get_by_role("link", name="Tổng quan tiêu chí", exact=True).click()
    expect(row(admin, "7.1").locator(".status--gap-data_only")).to_be_visible()

    # Phone width: no horizontal page scroll.
    phone = browser.new_page(viewport={"width": 390, "height": 844})
    phone.on("pageerror", lambda e: errors.append(str(e)))
    signin(phone, f["schoolAdminEmail"], base)
    expect(phone.get_by_text("Mức hoàn thiện hồ sơ")).to_be_visible(timeout=20000)
    shot(phone, "5-phone")
    assert phone.evaluate("document.documentElement.scrollWidth <= window.innerWidth + 1"), "horizontal overflow on phone"
    # The reader on a phone: the contents become a picker above the text.
    phone.get_by_role("navigation", name="Hồ sơ kiểm định").get_by_role("link", name="Đọc SAR", exact=True).click()
    expect(phone.locator(".dossier-reading__text")).to_contain_text("CTĐT công bố PLO trên website khoa")
    expect(phone.locator(".dossier-toc")).to_be_hidden()
    expect(phone.get_by_label("Chọn phần SAR")).to_be_visible()
    shot(phone, "5b-phone-reader")
    assert phone.evaluate("document.documentElement.scrollWidth <= window.innerWidth + 1"), "horizontal overflow in the phone reader"

    # Lecturer: the dossier opens on the SAR reader; reading works, writing does not; no pipeline internals.
    lecturer = browser.new_page(viewport={"width": 1280, "height": 900})
    lecturer.on("pageerror", lambda e: errors.append(str(e)))
    signin(lecturer, f["lecturerEmail"], base)
    expect(lecturer).to_have_url(re.compile(rf"{base}/read$"), timeout=20000)
    tabs = lecturer.get_by_role("navigation", name="Hồ sơ kiểm định")
    expect(tabs.get_by_role("link")).to_have_text(["Đọc SAR", "Tổng quan tiêu chí", "Kho minh chứng", re.compile("^Cần bổ sung")])
    expect(lecturer.locator(".dossier-toc__code")).to_have_text(["1.1", "1.2", "4.2"])
    expect(lecturer.get_by_role("heading", name=re.compile(r"^Tiêu chí 1\.1"))).to_be_visible()
    lecturer.locator(".dossier-toc__item").filter(has_text="1.2").click()
    expect(lecturer.locator(".dossier-reading__text table.dossier-sar-table")).to_be_visible()
    lecturer.get_by_role("navigation", name="Chuyển phần").get_by_role("button", name="4.2 →").click()
    expect(lecturer.get_by_role("heading", name=re.compile(r"^Tiêu chí 4\.2"))).to_be_visible()
    shot(lecturer, "6-lecturer-reader")
    lecturer.get_by_role("link", name="Xem minh chứng và đánh giá của tiêu chí 4.2 →").click()
    expect(lecturer.get_by_role("heading", name=re.compile(r"^Tiêu chí 4\.2"))).to_be_visible(timeout=20000)
    expect(lecturer.get_by_role("heading", name=re.compile(r"^Nhận định trong SAR"))).to_be_visible()
    expect(lecturer.get_by_role("button", name=re.compile(r"^Chấp nhận claim"))).to_have_count(0)
    expect(lecturer.get_by_role("button", name=re.compile("Gợi ý minh chứng"))).to_have_count(0)
    expect(lecturer.locator(".dossier-rubric__item").first).to_be_visible()  # the rubric is readable…
    expect(lecturer.locator(".dossier-rubric select")).to_have_count(0)     # …but only a school admin decides
    expect(lecturer.locator(".dossier-rubric")).not_to_contain_text("fake-sar-model")  # no model or prompt versions
    lecturer.get_by_role("link", name="Tổng quan tiêu chí", exact=True).first.click()
    expect(row(lecturer, "4.2").locator("td")).to_have_count(6)  # the reader's columns, without the pipeline counts
    expect(lecturer.get_by_text("Liên kết chờ duyệt")).to_have_count(0)
    lecturer.get_by_role("link", name="Kho minh chứng", exact=True).click()
    expect(lecturer.get_by_role("button", name="Tìm", exact=True)).to_be_visible()
    expect(lecturer.get_by_role("button", name="Tải minh chứng", exact=True)).to_have_count(0)
    expect(lecturer.locator(".dossier-evlist__item").first).to_be_visible()
    expect(lecturer.locator(".status[class*='status--kb-']")).to_have_count(0)
    expect(lecturer.get_by_role("button", name=re.compile("^Thao tác khác"))).to_have_count(0)
    expect(lecturer.get_by_role("group", name="Loại minh chứng").get_by_role("button", name="SAR dẫn, chưa có file")).to_have_count(0)
    lecturer.get_by_role("group", name="Loại minh chứng").get_by_role("button", name="Dữ liệu học vụ").click()
    lecturer.locator(".dossier-evlist__item").first.get_by_role("link", name="Xem", exact=True).click()
    expect(lecturer.locator(".dossier-lms-table").first).to_be_visible()
    expect(lecturer.get_by_role("button", name="Trợ lý AI")).to_have_count(0)
    shot(lecturer, "7-lecturer-lms")
    student = browser.new_page(viewport={"width": 390, "height": 844})
    student.on("pageerror", lambda e: errors.append(str(e)))
    signin(student, f["studentEmail"], base)
    expect(student.get_by_role("heading", name=re.compile("^Hồ sơ kiểm định"))).to_have_count(0)

    browser.close()
    assert not errors, errors
print("PASS dossier UI smoke")
