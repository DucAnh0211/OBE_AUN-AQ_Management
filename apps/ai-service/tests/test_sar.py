import app  # Initialize the repository module path for native test execution.
import base64
import io
import json
import time
import unittest
from unittest.mock import patch
from zipfile import ZipFile

from fastapi.testclient import TestClient

from app.main import app
from modules.sv4.accreditation.ai import settings
from modules.sv4.accreditation.ai.classification import claims as c
from modules.sv4.accreditation.ai.ingestion import citations, cut, layout, mapping, outline, sections
from modules.sv4.accreditation.ai.ingestion.layout import Block

KEY = "k" * 40
FRAMEWORK = {"1": ["1.1", "1.2"], "4": ["4.1", "4.2", "4.5"]}
STATEMENTS = {
    "1.1": "Kết quả học tập mong đợi của CTĐT được xây dựng theo thang đo tư duy được lựa chọn",
    "1.2": "Kết quả học tập mong đợi của tất cả các học phần được xây dựng phù hợp và tương thích với kết quả học tập mong đợi của CTĐT",
    "4.1": "Các phương pháp đánh giá kết quả học tập của người học đa dạng",
    "4.2": "Các quy định về đánh giá kết quả học tập, phúc khảo được phát biểu rõ ràng, phổ biến đến người học",
    "4.5": "Các phương pháp đánh giá bảo đảm đo lường được mức độ đạt kết quả học tập mong đợi",
}
CRITERIA = [{"code": k, "title": {"1": "Kết quả học tập mong đợi", "4": "Đánh giá kết quả học tập"}[k],
             "requirements": [{"code": r, "statement": STATEMENTS[r]} for r in v]} for k, v in FRAMEWORK.items()]
SAR = [
    {"locator": "Trang 1", "text": "BÁO CÁO TỰ ĐÁNH GIÁ\nMỤC LỤC\nTiêu chuẩn 1. Kết quả học tập mong đợi ........ 5\n"
                                   "Tiêu chí 1.1. Kết quả học tập được xây dựng ....... 6\nTiêu chuẩn 4. Đánh giá người học\t21"},
    {"locator": "Trang 5", "text": "Tiêu chuẩn 1. Kết quả học tập mong đợi\nPhần mở đầu của tiêu chuẩn 1.\n"
                                   "Tiêu chí 1.1. Kết quả học tập được xây dựng theo thang Bloom\n"
                                   "CTĐT công bố 10 PLO trên website khoa [H1.01.01.01]. PLO được rà soát 2 năm một lần."},
    {"locator": "Trang 6", "text": "1.2 Chuẩn đầu ra học phần tương thích với PLO\nMa trận CLO–PLO có trong đề cương [H1.01.02.03]."},
    {"locator": "Trang 21", "text": "Criterion 4\nTiêu chí 4.2: Quy định đánh giá được công bố\n"
                                    "Điểm học phần tính theo thang 10.\n4.5 điểm là ngưỡng đạt của một số học phần.\nQuy chế đánh giá phát cho sinh viên."},
]
MARKDOWN = """# BÁO CÁO TỰ ĐÁNH GIÁ
## Phần 1. Tổng quan
Giới thiệu trường.
# Tiêu chuẩn 1. Kết quả học tập mong đợi
## Tiêu chí 1.1. Kết quả học tập mong đợi được xây dựng theo thang đo tư duy
CTĐT công bố PLO trên website khoa [H1.01.01.01].
## Tiêu chí 1.2. Kết quả học tập của học phần tương thích
Ma trận CLO–PLO được rà soát hằng năm.

| Năm | Số PLO |
| --- | --- |
| 2024 | 10 |
| 2025 | 11 |
# Tiêu chuẩn 4. Đánh giá kết quả học tập
## Tiêu chí 4.2. Các quy định về đánh giá được phổ biến
Rubric chấm bài được công bố cho sinh viên.
""".encode()


def png(size=(20, 20)) -> bytes:
    from PIL import Image
    buffer = io.BytesIO()
    Image.new("RGB", size, "red").save(buffer, "PNG")
    return buffer.getvalue()


def utf16(text: str) -> str:
    return "<FEFF" + text.encode("utf-16-be").hex().upper() + ">"


def pdf_with_bookmarks(titles=("PHẦN 2 - TIÊU CHÍ AUN-QA", "2.1. TIÊU CHUẨN 1: KẾT QUẢ HỌC TẬP MONG ĐỢI", "2.1.1. Kết quả học tập mong đợi"),
                       lines=(("Criterion 1",), ("ELOs",))) -> bytes:
    """Two pages and a two-level outline whose destinations carry XYZ positions, as Word writes them."""
    part, criterion, requirement = titles
    objects = {
        1: "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R >>",
        2: "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
        3: "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 9 0 R /Resources << /Font << /F1 10 0 R >> >> >>",
        4: "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Contents 11 0 R /Resources << /Font << /F1 10 0 R >> >> >>",
        5: "<< /Type /Outlines /First 6 0 R /Last 6 0 R /Count 3 >>",
        6: f"<< /Title {utf16(part)} /Parent 5 0 R /First 7 0 R /Last 8 0 R /Count 2 /Dest [3 0 R /XYZ 0 780 0] >>",
        7: f"<< /Title {utf16(criterion)} /Parent 6 0 R /Next 8 0 R /Dest [3 0 R /XYZ 0 700 0] >>",
        8: f"<< /Title {utf16(requirement)} /Parent 6 0 R /Prev 7 0 R /Dest [4 0 R /XYZ 0 500 0] >>",
        10: "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
    }
    streams = {number: page if isinstance(page, str) else "\n".join(f"BT /F1 12 Tf 72 {690 - 40 * i} Td ({line}) Tj ET" for i, line in enumerate(page))
               for number, page in zip((9, 11), lines)}
    out = io.BytesIO()
    out.write(b"%PDF-1.4\n")
    offsets = {}
    for number in sorted({**objects, **streams}):
        offsets[number] = out.tell()
        if number in streams:
            data = streams[number].encode()
            out.write(f"{number} 0 obj\n<< /Length {len(data)} >>\nstream\n".encode() + data + b"\nendstream\nendobj\n")
        else:
            out.write(f"{number} 0 obj\n{objects[number]}\nendobj\n".encode())
    xref = out.tell()
    out.write(f"xref\n0 {max(offsets) + 1}\n0000000000 65535 f \n".encode())
    for number in range(1, max(offsets) + 1):
        out.write(f"{offsets[number]:010d} 00000 n \n".encode())
    out.write(f"trailer\n<< /Size {max(offsets) + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n".encode())
    return out.getvalue()


W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"


def docx(body: str, picture: tuple[str, bytes] | None = None) -> bytes:
    name, data = picture or ("image1.png", png())
    document = (f'<w:document xmlns:w="{W}" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" '
                'xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><w:body>' + body + "</w:body></w:document>")
    styles = (f'<w:styles xmlns:w="{W}"><w:style w:styleId="Heading1"><w:name w:val="heading 1"/><w:pPr><w:outlineLvl w:val="0"/></w:pPr></w:style>'
              '<w:style w:styleId="Heading2"><w:name w:val="heading 2"/></w:style>'
              '<w:style w:styleId="TieuDe2"><w:name w:val="Tiêu đề 2"/><w:basedOn w:val="Heading2"/></w:style></w:styles>')
    rels = ('<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
            f'<Relationship Id="rId5" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="media/{name}"/>'
            '</Relationships>')
    buffer = io.BytesIO()
    with ZipFile(buffer, "w") as archive:
        archive.writestr("word/document.xml", document)
        archive.writestr("word/styles.xml", styles)
        archive.writestr("word/_rels/document.xml.rels", rels)
        archive.writestr(f"word/media/{name}", data)
    return buffer.getvalue()


DOCX_BODY = (
    "<w:p><w:pPr><w:pStyle w:val='Heading1'/></w:pPr><w:r><w:t>Tiêu chuẩn 4. Đánh giá kết quả học tập</w:t></w:r></w:p>"
    "<w:p><w:pPr><w:pStyle w:val='TieuDe2'/></w:pPr><w:r><w:t>Tiêu chí 4.2. Các quy định về đánh giá được phổ biến</w:t></w:r></w:p>"
    "<w:p><w:r><w:t>Quy chế đánh giá công bố trên website</w:t></w:r></w:p>"
    "<w:p><w:r><w:t>trong tuần sinh hoạt công dân.</w:t></w:r></w:p>"
    "<w:tbl><w:tr><w:tc><w:p><w:r><w:t>Năm</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Phúc khảo</w:t></w:r></w:p></w:tc></w:tr>"
    "<w:tr><w:tc><w:p><w:r><w:t>2025</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>12</w:t></w:r></w:p></w:tc></w:tr></w:tbl>"
    "<w:p><w:r><w:drawing><a:graphic><a:graphicData><a:blip r:embed='rId5'/></a:graphicData></a:graphic></w:drawing></w:r></w:p>"
    "<w:p><w:pPr><w:pStyle w:val='Heading1'/></w:pPr><w:r><w:t>PHỤ LỤC</w:t></w:r></w:p>"
    "<w:p><w:r><w:t>Danh mục minh chứng.</w:t></w:r></w:p>")


def lines(parts: list[dict]) -> list[str]:
    return [line.strip() for part in parts for line in part["text"].split("\n")]


class ScanTests(unittest.TestCase):
    def test_headings_toc_and_numbers(self):
        text = lines(SAR)
        events = sections.scan(text, FRAMEWORK)
        # The table of contents is not a heading, and "4.5 điểm" is body text of 4.2.
        self.assertEqual([events[i] for i in sorted(events)], [("1", None), ("1", "1.1"), ("1", "1.2"), ("4", None), ("4", "4.2")])
        self.assertEqual(text[min(events)], "Tiêu chuẩn 1. Kết quả học tập mong đợi")

    def test_bare_criterion_heading_and_no_backward_jump(self):
        events = sections.scan(["Tiêu chuẩn 4", "Nội dung 4.", "Tiêu chí 1.1 Lạc chỗ", "Vẫn là tiêu chuẩn 4."], FRAMEWORK)
        self.assertEqual(events, {0: ("4", None)})

    def test_chapter_outline_numbering(self):
        # Shape of a real Vietnamese SAR: chapters "1.1."/"3.1." around "2.N. TIÊU CHUẨN N" and "2.N.M." requirements.
        text = ["1.1. TÓM TẮT BÁO CÁO TỰ ĐÁNH GIÁ (Executive Summary)", "Báo cáo gồm bốn phần.", "PHẦN 2 - TIÊU CHÍ AUN-QA",
                "2.1. TIÊU CHUẨN 1: KẾT QUẢ HỌC TẬP MONG ĐỢI", "2.1.1. Chuẩn đầu ra của CTĐT được xây dựng theo thang Bloom",
                "1.1, 1.2 – dữ liệu", "Phần 1 - Kiến thức đại cương gồm 30 tín chỉ.", "2.1.2 Chuẩn đầu ra học phần tương thích",
                "2.4. TIÊU CHUẨN 4: ĐÁNH GIÁ KẾT QUẢ HỌC TẬP", "2.4.2. Các quy định về đánh giá được phổ biến",
                "PHẦN 3 - PHÂN TÍCH ĐIỂM MẠNH VÀ TỒN TẠI", "3.1. NHỮNG ĐIỂM MẠNH, TỒN TẠI CỦA TỪNG TIÊU CHÍ"]
        events = sections.scan(text, FRAMEWORK)
        self.assertEqual(events, {2: None, 3: ("1", None), 4: ("1", "1.1"), 7: ("1", "1.2"), 8: ("4", None), 9: ("4", "4.2"), 10: None})


class LayoutTests(unittest.TestCase):
    def test_markdown_headings_paragraphs_and_tables(self):
        blocks = layout.read("sar.md", MARKDOWN, time.monotonic() + 30)
        self.assertEqual([(b.level, b.text) for b in blocks if b.level][:3],
                         [(1, "BÁO CÁO TỰ ĐÁNH GIÁ"), (2, "Phần 1. Tổng quan"), (1, "Tiêu chuẩn 1. Kết quả học tập mong đợi")])
        table = next(b for b in blocks if b.kind == "table")
        self.assertEqual(table.rows, [["Năm", "Số PLO"], ["2024", "10"], ["2025", "11"]])  # the |---| rule is not a row
        self.assertNotIn("2024", " ".join(b.text for b in blocks if b.kind == "text"))

    def test_docx_heading_styles_tables_and_images(self):
        blocks = layout.read("sar.docx", docx(DOCX_BODY), time.monotonic() + 30)
        self.assertEqual([(b.kind, b.level) for b in blocks], [("text", 1), ("text", 2), ("text", None), ("text", None), ("table", None),
                                                                ("image", None), ("text", 1), ("text", None)])
        self.assertEqual(blocks[4].rows, [["Năm", "Phúc khảo"], ["2025", "12"]])
        self.assertEqual((blocks[5].content_type, blocks[5].image), ("image/png", png()))
        self.assertTrue(all(b.paragraph for b in blocks if b.kind == "text"))

    def test_docx_pictures_are_typed_by_signature(self):
        # Word often keeps a PNG under ".jpg"; an EMF cannot be shown by a browser and stays a picture without bytes.
        for name, data, expected in (("image1.jpg", png(), "image/png"), ("image1.emf", b"\x01\x00\x00\x00EMF", None)):
            picture = next(b for b in layout.read("sar.docx", docx(DOCX_BODY, (name, data)), time.monotonic() + 30) if b.kind == "image")
            self.assertEqual((picture.content_type, picture.image), (expected, data if expected else None))

    def test_docx_frame_around_a_heading_is_text(self):
        framed = ("<w:tbl><w:tr><w:tc><w:p><w:pPr><w:pStyle w:val='Heading2'/></w:pPr><w:r><w:t>Tiêu chí 4.2. Các quy định</w:t></w:r></w:p>"
                  "<w:p><w:r><w:t>Nội dung trong khung.</w:t></w:r></w:p></w:tc></w:tr></w:tbl>")
        blocks = layout.read("sar.docx", docx(framed), time.monotonic() + 30)
        self.assertEqual([(b.kind, b.level, b.text) for b in blocks], [("text", 2, "Tiêu chí 4.2. Các quy định"), ("text", None, "Nội dung trong khung.")])

    def test_page_furniture_and_split_tables(self):
        header = "Báo cáo tự đánh giá CTĐT Khoa học máy tính"
        bodies = {1: ["Mở đầu.", "Phần giữa.", "Đoạn cuối."], 2: ["Một.", "Hai.", "Kết quả xem trên"], 3: ["Ba.", "Bốn.", "Năm."]}
        blocks = []
        for page, body in bodies.items():
            blocks += [Block("text", page, 10, header)] + [Block("text", page, 100 + 20 * i, t) for i, t in enumerate(body)]
            blocks.append(Block("text", page, 780, str(page)))
        blocks.append(Block("text", 2, 790, "Trang sinh viên."))
        kept = [b.text for b in layout._without_page_furniture(blocks)]
        self.assertNotIn(header, kept)
        self.assertNotIn("2", kept)
        self.assertIn("Trang sinh viên.", kept)  # an edge line that does not repeat is text
        self.assertIn("Phần giữa.", kept)
        tables = [Block("table", 4, 600, rows=[["Năm", "Tỷ lệ"]], columns=3), Block("table", 5, 40, rows=[["2024", "92%", "x"]], columns=3),
                  Block("text", 5, 300, "Đoạn giữa."), Block("table", 6, 40, rows=[["A", "B"]], columns=3)]
        layout._mark_continued_tables(tables)
        self.assertEqual([b.continued for b in tables], [False, True, False, False])  # text in between: another table

    def test_pdf_ruled_table_keeps_cells_and_its_picture(self):
        def at(x, y, text):
            return f"BT /F1 12 Tf {x} {y} Td ({text}) Tj ET"
        rules = "".join(f"72 {y} m 372 {y} l S\n" for y in (640, 610, 580)) + "".join(f"{x} 580 m {x} 640 l S\n" for x in (72, 222, 372))
        framed = "72 300 m 372 300 l S\n72 260 m 372 260 l S\n72 260 m 72 300 l S\n372 260 m 372 300 l S\n"  # one cell: a boxed heading
        page = "\n".join([at(72, 700, "Before the table."), rules, at(80, 620, "Year"), at(230, 620, "Rate"), at(80, 590, "2025"), at(230, 590, "90 percent"),
                          at(72, 540, "After the table."), framed, at(80, 275, "4.2. Policies are explicit")])
        blocks = [b for b in layout.read("sar.pdf", pdf_with_bookmarks(lines=(page, ("Second page.",))), time.monotonic() + 60) if b.page == 1]
        self.assertEqual([(b.kind, b.text) for b in blocks],
                         [("text", "Before the table."), ("table", ""), ("text", "After the table."), ("text", "4.2. Policies are explicit")])
        self.assertEqual(blocks[1].rows, [["Year", "Rate"], ["2025", "90 percent"]])
        self.assertEqual(blocks[1].content_type, "image/png")
        self.assertTrue(blocks[1].image.startswith(b"\x89PNG"))

    def test_pdf_pictures_are_cut_out_and_decoration_is_not(self):
        import pypdfium2 as pdfium
        from PIL import Image
        document = pdfium.PdfDocument.new()
        band = (0, 700, 600, 100)
        for boxes in ([band], [band, (100, 100, 300, 200)], [band], [band, (50, 50, 5, 5)], [band, (0, 0, 600, 800)]):
            page = document.new_page(600, 800)
            for x, y, w, h in boxes:
                image = pdfium.PdfImage.new(document)
                image.set_bitmap(pdfium.PdfBitmap.from_pil(Image.new("RGB", (20, 20), "red")))
                image.set_matrix(pdfium.PdfMatrix().scale(w, h).translate(x, y))
                page.insert_obj(image)
            page.gen_content()
        buffer = io.BytesIO()
        document.save(buffer)
        with pdfium.PdfDocument(buffer.getvalue()) as pdf:
            boxes = layout._picture_boxes(pdf)
            self.assertEqual([len(b) for b in boxes], [0, 1, 0, 0, 0])  # band repeated, icon too small, full-page scan
            self.assertEqual(boxes[1][0], (100.0, 500.0, 400.0, 700.0))  # measured from the page top
            picture, content_type = layout._crop(pdf[1], boxes[1][0], 800.0)
        self.assertEqual(content_type, "image/png")
        self.assertTrue(picture.startswith(b"\x89PNG"))


class OutlineTests(unittest.TestCase):
    def test_pdf_bookmarks_with_positions(self):
        nodes, source, warning = outline.read("sar.pdf", pdf_with_bookmarks(), CRITERIA, time.monotonic() + 30)
        self.assertEqual((source, warning), ("bookmark", None))
        self.assertEqual([(n["ordinal"], n["level"], n["page"], n["top"]) for n in nodes], [(1, 1, 1, 20.0), (2, 2, 1, 100.0), (3, 2, 2, 300.0)])
        self.assertEqual(nodes[1]["title"], "2.1. TIÊU CHUẨN 1: KẾT QUẢ HỌC TẬP MONG ĐỢI")

    def test_docx_heading_styles(self):
        nodes, source, _ = outline.read("sar.docx", docx(DOCX_BODY), CRITERIA, time.monotonic() + 30)
        self.assertEqual(source, "heading")
        self.assertEqual([(n["level"], n["title"]) for n in nodes], [(1, "Tiêu chuẩn 4. Đánh giá kết quả học tập"),
                                                                    (2, "Tiêu chí 4.2. Các quy định về đánh giá được phổ biến"), (1, "PHỤ LỤC")])

    def test_numbering_when_the_file_has_no_outline(self):
        text = "\n".join(lines(SAR)).encode()
        nodes, source, warning = outline.read("sar.txt", text, CRITERIA, time.monotonic() + 30)
        self.assertEqual(source, "detected")
        self.assertIn("không có mục lục điện tử", warning)
        self.assertEqual([n["title"] for n in nodes][:2], ["Tiêu chuẩn 1. Kết quả học tập mong đợi", "Tiêu chí 1.1. Kết quả học tập được xây dựng theo thang Bloom"])


    def test_useless_bookmarks_give_way_to_numbering(self):
        # Bookmarks of a merged file ("Page 1"…) name no requirement: the headings on the pages do.
        content = pdf_with_bookmarks(("Page 1", "Page 2", "Page 3"),
                                     (("Criterion 1. Expected Learning Outcomes", "1.1. Outcomes are formulated", "Body text of it."),
                                      ("1.2. Courses are aligned", "Criterion 4. Student Assessment", "4.2. Policies are explicit")))
        nodes, source, warning = outline.read("sar.pdf", content, CRITERIA, time.monotonic() + 30)
        self.assertEqual(source, "detected")
        self.assertIsNotNone(warning)
        self.assertEqual([n["suggestion"]["requirementCode"] or n["suggestion"]["criterionCode"] for n in nodes], ["1", "1.1", "1.2", "4", "4.2"])
        self.assertEqual([n["page"] for n in nodes], [1, 1, 2, 2, 2])

    def test_a_file_without_any_outline(self):
        nodes, source, warning = outline.read("sar.txt", "Một tài liệu không có cấu trúc AUN.".encode(), CRITERIA, time.monotonic() + 30)
        self.assertEqual((nodes, source), ([], "detected"))
        self.assertIn("Không đọc được mục lục", warning)


class MappingTests(unittest.TestCase):
    def test_suggestions_by_code_statement_and_part(self):
        titles = ["PART 1 - TỔNG QUAN", "1.1. TÓM TẮT BÁO CÁO TỰ ĐÁNH GIÁ", "PHẦN 2 - TIÊU CHÍ AUN-QA",
                  "2.1. TIÊU CHUẨN 1: KẾT QUẢ HỌC TẬP MONG ĐỢI (Expected Learning Outcomes)",
                  "2.1.1. Kết quả học tập mong đợi của CTĐT được xây dựng theo thang đo tư duy được lựa chọn",
                  "2.1.2 Một tiêu đề khác hẳn câu chữ tiêu chí", "Bảng 1.2.1. Ma trận CLO–PLO",
                  "Kết quả học tập mong đợi của tất cả các học phần được xây dựng phù hợp", "Hoạt động khác của khoa",
                  "PHẦN 3 - PHÂN TÍCH ĐIỂM MẠNH VÀ TỒN TẠI", "3.1. NHỮNG ĐIỂM MẠNH, TỒN TẠI CỦA TỪNG TIÊU CHÍ"]
        nodes = [{"ordinal": i + 1, "title": t} for i, t in enumerate(titles)]
        self.assertIsNone(mapping.suggest(nodes, CRITERIA))
        got = [(n["suggestion"]["kind"], n["suggestion"]["requirementCode"] or n["suggestion"]["criterionCode"]) for n in nodes]
        self.assertEqual(got, [("none", None), ("none", None), ("none", None), ("criterion", "1"), ("requirement", "1.1"),
                               ("requirement", "1.2"), ("merge", None), ("requirement", "1.2"), ("merge", None), ("none", None), ("none", None)])
        confidence = [n["suggestion"]["confidence"] for n in nodes]
        self.assertGreaterEqual(confidence[4], mapping.HIGH)  # code and statement agree
        self.assertLess(confidence[5], mapping.HIGH)  # code only: a person should look

    def test_a_criterion_the_framework_lacks_is_reported_and_nothing_is_certain(self):
        nodes = [{"ordinal": 1, "title": "Tiêu chuẩn 1. Kết quả học tập mong đợi"}, {"ordinal": 2, "title": "Tiêu chuẩn 11. Đầu ra"}]
        self.assertIn("11", mapping.suggest(nodes, CRITERIA))
        self.assertTrue(all(n["suggestion"]["confidence"] < mapping.HIGH for n in nodes))

    def test_tieu_chi_as_the_name_of_a_criterion(self):
        titles = ["Tiêu chí 1: Kết quả học tập mong đợi", "1.1. Kết quả học tập mong đợi được xây dựng theo thang đo tư duy",
                  "Tiêu chí 4: Đánh giá kết quả học tập", "4.2. Các quy định về đánh giá kết quả học tập"]
        nodes = [{"ordinal": i, "title": t} for i, t in enumerate(titles, 1)]
        self.assertIsNone(mapping.suggest(nodes, CRITERIA))
        self.assertEqual([(n["suggestion"]["kind"], n["suggestion"]["requirementCode"] or n["suggestion"]["criterionCode"]) for n in nodes],
                         [("criterion", "1"), ("requirement", "1.1"), ("criterion", "4"), ("requirement", "4.2")])
        self.assertTrue(all(n["suggestion"]["confidence"] >= mapping.HIGH for n in nodes))

    def test_an_english_sar_and_a_criterion_named_otherwise(self):
        english = [dict(c, titleEn={"1": "Expected Learning Outcomes", "4": "Student Assessment"}[c["code"]],
                        requirements=[dict(r, statementEn="The assessment policies are shown to be explicit" if r["code"] == "4.2" else "") for r in c["requirements"]])
                   for c in CRITERIA]
        titles = ["Criterion 4. Student Assessment", "4.2. Assessment policies are shown to be explicit", "Criterion 1. Campus Infrastructure"]
        nodes = [{"ordinal": i, "title": t} for i, t in enumerate(titles, 1)]
        mapping.suggest(nodes, english)
        self.assertEqual([n["suggestion"]["confidence"] >= mapping.HIGH for n in nodes], [True, True, False])  # the number alone is not enough

    def test_similarity(self):
        self.assertEqual(mapping.similarity("Kết quả học tập mong đợi", STATEMENTS["1.1"]), 1.0)
        self.assertEqual(mapping.similarity("Cơ sở vật chất", STATEMENTS["1.1"]), 0.0)


class CutTests(unittest.TestCase):
    def blocks(self):
        return [
            Block("text", 1, 50, "MỤC LỤC"),
            Block("text", 1, 100, "2.1. TIÊU CHUẨN 1: KẾT QUẢ HỌC TẬP MONG ĐỢI"),
            Block("text", 1, 130, "Tổng quan tiêu chuẩn 1."),
            Block("text", 1, 300, "2.1.1. Kết quả học tập mong đợi của CTĐT được xây dựng theo thang đo"),
            Block("text", 1, 315, "tư duy được lựa chọn"),
            Block("text", 1, 340, "Trường đã ban hành chuẩn đầu ra của chương trình đào tạo theo thang Bloom và công bố"),
            Block("text", 1, 355, "trên website khoa [H1.01.01.01]."),
            Block("table", 1, 400, rows=[["Năm", "Số PLO"], ["2025", "10"]]),
            Block("text", 2, 60, "Bảng 1.1.2. Đối sánh chuẩn đầu ra"),
            Block("image", 2, 100, image=b"\x89PNG-bytes", content_type="image/png"),
            Block("text", 2, 400, "PHẦN 3 - PHÂN TÍCH ĐIỂM MẠNH VÀ TỒN TẠI"),
            Block("text", 2, 420, "Điểm mạnh chung của chương trình."),
        ]

    def nodes(self):
        return [
            {"ordinal": 1, "kind": "criterion", "criterionCode": "1", "requirementCode": None, "page": 1, "top": 98.0,
             "title": "2.1. TIÊU CHUẨN 1: KẾT QUẢ HỌC TẬP MONG ĐỢI"},
            {"ordinal": 2, "kind": "requirement", "criterionCode": "1", "requirementCode": "1.1", "page": 1, "top": None,
             "title": "2.1.1. Kết quả học tập mong đợi của CTĐT được xây dựng theo thang đo tư duy được lựa chọn"},
            {"ordinal": 3, "kind": "merge", "criterionCode": None, "requirementCode": None, "page": 2, "top": 58.0, "title": "Bảng 1.1.2. Đối sánh chuẩn đầu ra"},
            {"ordinal": 4, "kind": "none", "criterionCode": None, "requirementCode": None, "page": 2, "top": 398.0, "title": "PHẦN 3 - PHÂN TÍCH ĐIỂM MẠNH VÀ TỒN TẠI"},
        ]

    def test_cut_at_the_confirmed_outline(self):
        result, warning = cut.cut(self.blocks(), self.nodes(), {"1.1", "1.2"})
        self.assertEqual([(s["criterionCode"], s["requirementCode"]) for s in result], [("1", None), ("1", "1.1")])
        intro, first = result
        self.assertEqual([b["text"] for b in intro["blocks"]], ["Tổng quan tiêu chuẩn 1."])  # the heading line is not body text
        self.assertEqual([b["kind"] for b in first["blocks"]], ["text", "table", "text", "image"])
        # A heading wrapped over two lines is gone; wrapped body lines are one paragraph; the merged caption stays.
        self.assertEqual(first["blocks"][0]["text"], "Trường đã ban hành chuẩn đầu ra của chương trình đào tạo theo thang Bloom và công bố "
                                                     "trên website khoa [H1.01.01.01].")
        self.assertEqual((first["blocks"][1]["label"], first["blocks"][1]["rows"]), ("Bảng 1", [["Năm", "Số PLO"], ["2025", "10"]]))
        self.assertEqual(first["blocks"][2]["text"], "Bảng 1.1.2. Đối sánh chuẩn đầu ra")
        self.assertEqual(base64.b64decode(first["blocks"][3]["image"]), b"\x89PNG-bytes")
        self.assertEqual((first["figureCount"], first["tableCount"]), (1, 1))
        self.assertIn("⟦Bảng 1⟧\n| Năm | Số PLO |\n| 2025 | 10 |", first["text"])  # the AI still reads the table
        self.assertIn("⟦Hình 1⟧", first["text"])
        self.assertNotIn("Điểm mạnh chung", first["text"])  # "none" drops the analysis part
        self.assertEqual((first["locatorStart"], first["locatorEnd"]), ("Trang 1", "Trang 2"))
        self.assertIn("1.2", warning)

    def test_two_nodes_of_one_requirement_make_one_section(self):
        nodes = self.nodes()
        nodes[2] = dict(nodes[2], kind="requirement", criterionCode="1", requirementCode="1.1")
        result, _ = cut.cut(self.blocks(), nodes, {"1.1"})
        self.assertEqual([s["requirementCode"] for s in result], [None, "1.1"])
        self.assertEqual(result[1]["figureCount"], 1)


    def test_a_table_over_two_pages_keeps_both_parts_and_their_pictures(self):
        blocks = self.blocks()
        blocks[7] = Block("table", 1, 400, rows=[["Năm", "Số PLO"]], image=b"\x89PNG-1", content_type="image/png")
        blocks.insert(8, Block("table", 2, 40, rows=[["2025", "10"]], image=b"\x89PNG-2", content_type="image/png", continued=True))
        result, _ = cut.cut(blocks, self.nodes(), {"1.1"})
        tables = [b for b in result[1]["blocks"] if b["kind"] == "table"]
        self.assertEqual([(b["label"], b["locator"], base64.b64decode(b["image"])) for b in tables],
                         [("Bảng 1", "Trang 1", b"\x89PNG-1"), ("Bảng 1 (tiếp)", "Trang 2", b"\x89PNG-2")])
        self.assertEqual((result[1]["tableCount"], result[1]["figureCount"]), (1, 1))

    def test_a_picture_that_cannot_be_cut_is_said_not_lost(self):
        blocks = self.blocks()
        blocks[9] = Block("image", 2, 100)
        result, warning = cut.cut(blocks, self.nodes(), {"1.1"})
        self.assertEqual(result[1]["figureCount"], 0)
        self.assertIn("xem bản gốc, Trang 2", result[1]["blocks"][-1]["text"])
        self.assertIn("1 hình", warning)


class CitationTests(unittest.TestCase):
    def test_codes(self):
        text = "Xem [H1.01.01.01], h4.04.02.01 và [MC-2.3/05]; điểm 4.5 hoặc [12] không phải mã. Lặp [H1.01.01.01]."
        self.assertEqual(citations.codes(text), ["H1.01.01.01", "H4.04.02.01", "MC-2.3/05"])


class ClaimTests(unittest.TestCase):
    window = SAR[1]["text"]

    def candidate(self, **kw):
        values = {"text": "CTĐT công bố 10 PLO trên website khoa", "quote": "CTĐT công bố 10 PLO trên website khoa [H1.01.01.01].",
                  "requirementCodes": ["1.1"], "citedCodes": [], "lmsTopics": ["plo_catalog"]}
        values.update(kw)
        return c.LlmClaim(**values)

    def test_grounding_keeps_only_what_the_text_supports(self):
        claim = c.ground(self.candidate(citedCodes=["H9.99.99.99", "h1.01.01.01"]), self.window, {"1.1", "1.2"}, "1.1")
        self.assertEqual(claim["citedCodes"], ["H1.01.01.01"])  # invented code dropped, real one kept once
        self.assertEqual(claim["requirementCodes"], ["1.1"])
        self.assertIsNone(c.ground(self.candidate(quote="CTĐT công bố 20 PLO trên website."), self.window, {"1.1"}, "1.1"))
        self.assertEqual(c.ground(self.candidate(requirementCodes=["7.1"]), self.window, {"1.1"}, "1.1")["requirementCodes"], ["1.1"])
        self.assertIsNone(c.ground(self.candidate(requirementCodes=["7.1"]), self.window, {"1.1"}, None))

    def test_extract_dedupes_and_reports_model(self):
        request = c.ClaimsRequest(criterionCode="1", requirementCode="1.1", heading="Tiêu chí 1.1", text=self.window,
                                  requirements=[c.RequirementInput(code="1.1", statement="ELOs are formulated")])
        answer = c.LlmClaims(claims=[self.candidate(), self.candidate(text="ctđt công bố 10 plo trên website khoa")])
        with patch.object(c.llm, "structured", return_value=answer) as call:
            result = c.extract(request)
        self.assertEqual(len(result["claims"]), 1)
        self.assertEqual(result["promptVersion"], "sar-claims/1")
        payload = call.call_args.args[3]
        self.assertEqual(payload["text"], self.window)
        self.assertIn("clo_plo_matrix", payload["lmsTopics"])

    def test_bullets_reach_the_model_as_dashes(self):
        text = self.window.replace("CTĐT công bố", "● CTĐT công bố", 1)
        request = c.ClaimsRequest(criterionCode="1", requirementCode="1.1", heading="1.1", text=text,
                                  requirements=[c.RequirementInput(code="1.1", statement="ELOs are formulated")])
        answer = c.LlmClaims(claims=[self.candidate(quote="- CTĐT công bố 10 PLO trên website khoa [H1.01.01.01].")])
        with patch.object(c.llm, "structured", return_value=answer) as call:
            result = c.extract(request)
        self.assertNotIn("●", call.call_args.args[3]["text"])
        self.assertEqual(len(result["claims"]), 1)  # the quote is grounded in the text the model saw

    def test_a_window_cut_short_is_asked_again_in_halves(self):
        text = "\n".join(f"Đoạn {i}: CTĐT công bố {i} PLO trên website khoa." for i in range(40))
        request = c.ClaimsRequest(criterionCode="1", requirementCode="1.1", heading="1.1", text=text,
                                  requirements=[c.RequirementInput(code="1.1", statement="ELOs are formulated")])
        seen = []

        def structured(model, schema, system, payload, **kw):
            seen.append(payload["text"])
            if len(seen) == 1:
                raise c.TruncatedError("cut short")
            first = payload["text"].split("\n")[0]
            return c.LlmClaims(claims=[self.candidate(text=first, quote=first)])

        with patch.object(c.llm, "structured", side_effect=structured):
            result = c.extract(request)
        self.assertEqual(len(seen), 3)
        self.assertEqual(seen[1] + "\n" + seen[2], text)
        self.assertEqual([x["text"] for x in result["claims"]], [seen[1].split("\n")[0], seen[2].split("\n")[0]])

    def test_a_window_that_keeps_failing_still_fails(self):
        request = c.ClaimsRequest(criterionCode="1", requirementCode="1.1", heading="1.1", text="x " * 1000,
                                  requirements=[c.RequirementInput(code="1.1", statement="ELOs are formulated")])
        with patch.object(c.llm, "structured", side_effect=c.TruncatedError("cut short")) as call:
            with self.assertRaises(c.TruncatedError):
                c.extract(request)
        self.assertEqual(call.call_count, 1 + c.MAX_SPLITS)  # the first half that cannot be split further fails the window

    def test_long_sections_are_windowed_on_paragraphs(self):
        text = "\n".join(["a" * 5000] * 5)
        parts = c.windows(text)
        self.assertTrue(all(len(p) <= c.WINDOW for p in parts))
        self.assertEqual("".join(p.replace("\n", "") for p in parts), "a" * 25000)


class SuggestionTests(unittest.TestCase):
    def request(self):
        from modules.sv4.accreditation.ai.classification.suggestions import EvidenceInput, SuggestionRequest
        return SuggestionRequest(requirementCode="1.4", statement="Stakeholder requirements are gathered", criterionCode="1",
                                 criterionTitle="Kết quả học tập mong đợi", status="sar_only",
                                 expectations=["Stakeholder input", "Curriculum review minutes and documents"],
                                 claims=["Khoa lấy ý kiến nhà tuyển dụng hằng năm"],
                                 evidence=[EvidenceInput(title="Phiếu khảo sát nhà tuyển dụng 2025", kind="document")])

    def test_suggestions_are_filtered_against_existing_evidence_and_guide(self):
        from modules.sv4.accreditation.ai.classification import suggestions as s
        answer = s.LlmSuggestions(matches=[], suggestions=[
            s.LlmSuggestion(title="Biên bản họp hội đồng rà soát CTĐT", reason="Chứng minh ý kiến các bên được phản ánh.",
                            kind="document", expectation="curriculum review minutes and documents"),
            s.LlmSuggestion(title="Phiếu khảo sát  nhà tuyển dụng 2025", reason="Đã có.", kind="document", expectation=None),
            s.LlmSuggestion(title="Báo cáo tổng hợp ý kiến cựu sinh viên", reason="Bổ sung bên liên quan.", kind="document", expectation="Invented list"),
        ])
        with patch.object(s.llm, "structured", return_value=answer):
            result = s.suggest(self.request())
        self.assertEqual([x["title"] for x in result["suggestions"]], ["Biên bản họp hội đồng rà soát CTĐT", "Báo cáo tổng hợp ý kiến cựu sinh viên"])
        self.assertEqual(result["suggestions"][0]["expectation"], "Curriculum review minutes and documents")  # copied back exactly
        self.assertIsNone(result["suggestions"][1]["expectation"])  # not an entry of the guide
        self.assertEqual(result["promptVersion"], "evidence-suggestions/2")


class RouteTests(unittest.TestCase):
    def setUp(self):
        self.client = TestClient(app)
        self.headers = {"X-Service-Key": KEY}

    def test_service_key_and_llm_configuration(self):
        with patch.object(settings, "SERVICE_KEY", KEY), patch.object(settings, "API_KEY", ""):
            self.assertEqual(self.client.get("/internal/accreditation/configuration").status_code, 401)
            config = self.client.get("/internal/accreditation/configuration", headers=self.headers).json()
            self.assertFalse(config["claimsConfigured"])
            body = {"criterionCode": "1", "requirementCode": "1.1", "heading": "x", "text": "y",
                    "requirements": [{"code": "1.1", "statement": "s"}]}
            self.assertEqual(self.client.post("/internal/accreditation/sar/claims", json=body, headers=self.headers).status_code, 503)

    def test_outline_then_cut(self):
        framework = json.dumps(CRITERIA)
        with patch.object(settings, "SERVICE_KEY", KEY):
            response = self.client.post("/internal/accreditation/sar/outline", headers=self.headers,
                                        files={"file": ("sar.md", MARKDOWN, "text/markdown")}, data={"framework": framework})
            self.assertEqual(response.status_code, 200, response.text)
            body = response.json()
            self.assertEqual(body["source"], "heading")
            confirmed = [dict(n, **{k: n["suggestion"][k] for k in ("kind", "criterionCode", "requirementCode")}) for n in body["nodes"]]
            self.assertEqual([n["kind"] for n in confirmed], ["none", "none", "criterion", "requirement", "requirement", "criterion", "requirement"])
            response = self.client.post("/internal/accreditation/sar/cut", headers=self.headers,
                                        files={"file": ("sar.md", MARKDOWN, "text/markdown")},
                                        data={"nodes": json.dumps(confirmed), "framework": framework})
            self.assertEqual(response.status_code, 200, response.text)
            result = {s["requirementCode"]: s for s in response.json()["sections"]}
            self.assertEqual(list(result), ["1.1", "1.2", "4.2"])
            self.assertEqual([b["kind"] for b in result["1.2"]["blocks"]], ["text", "table"])
            self.assertIn("4.1", response.json()["warning"])
            bad = self.client.post("/internal/accreditation/sar/outline", headers=self.headers,
                                   files={"file": ("sar.md", MARKDOWN, "text/markdown")}, data={"framework": "not json"})
            self.assertEqual(bad.status_code, 400)
            bad = self.client.post("/internal/accreditation/sar/cut", headers=self.headers, files={"file": ("sar.md", MARKDOWN, "text/markdown")},
                                   data={"nodes": json.dumps([{"ordinal": 1, "kind": "maybe"}]), "framework": framework})
            self.assertEqual(bad.status_code, 400)


if __name__ == "__main__":
    unittest.main()
