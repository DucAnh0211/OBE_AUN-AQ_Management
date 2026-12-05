"""A SAR as ordered, typed blocks — text lines, tables and images — each with its position.

Tables and images are kept out of the text: a table keeps its rows and cells, an image is cut out as a picture.
Positions order everything: (page, points from the page top) on a PDF; (0, block index) in DOCX, TXT and Markdown.
PDF pages without a text layer are read by the SV5 extractor (OCR); a PDF's page numbers and running headers/footers
are dropped here, so they never reach a section.
"""
import io
import re
import time
from collections import Counter
from dataclasses import dataclass
from pathlib import Path
from xml.etree import ElementTree
from zipfile import ZipFile

import pdfplumber
import pypdfium2 as pdfium
import pypdfium2.raw as pdfium_c

from modules.sv5.knowledge.ai.errors import PipelineError
from modules.sv5.knowledge.ai.extraction import extract as extract_text

from . import sections as rules

MIN_IMAGE, MAX_IMAGE = 0.02, 0.85  # share of the page: icons below, full-page scans above
MAX_IMAGES = 300
MAX_IMAGE_BYTES = 1_500_000
MAX_IMAGES_TOTAL = 20_000_000  # for the images and again for the table pictures: one response carries them all
MAX_IMAGE_SIDE = 1600
MAX_TABLE_ROWS, MAX_TABLE_COLUMNS, MAX_CELL = 400, 30, 2000

_W = "{http://schemas.openxmlformats.org/wordprocessingml/2006/main}"
_R = "{http://schemas.openxmlformats.org/officeDocument/2006/relationships}"
_A = "{http://schemas.openxmlformats.org/drawingml/2006/main}"
_REL = "{http://schemas.openxmlformats.org/package/2006/relationships}"
_MD_HEADING = re.compile(r"^(#{1,6})\s+(.+?)\s*#*$")
_MD_RULE = re.compile(r"^\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)*\|?$")


@dataclass
class Block:
    kind: str  # "text" | "table" | "image" | "break" (a paragraph boundary in TXT/MD)
    page: int  # 1-based PDF page; 0 for DOCX/TXT/MD
    top: float  # points from the page top (PDF) or block index (other formats)
    text: str = ""
    level: int | None = None  # heading level from DOCX styles or Markdown
    paragraph: bool = False  # a whole paragraph (DOCX): never joined with its neighbours
    rows: list[list[str]] | None = None
    image: bytes | None = None  # None on an "image" block: there is a picture, but it could not be cut out
    content_type: str | None = None
    columns: int = 0  # of a PDF table as printed, before empty columns are dropped
    continued: bool = False  # a table that goes on from the page before

    @property
    def position(self) -> tuple[int, float]:
        return self.page, self.top

    @property
    def locator(self) -> str:
        return f"Trang {self.page}" if self.page else f"Đoạn {int(self.top) + 1}"


def picture_type(data: bytes) -> str | None:
    """By signature, never by file extension: Word often keeps a PNG under ".jpg"; EMF/WMF and the like are None."""
    if data.startswith(b"\x89PNG\r\n\x1a\n"):
        return "image/png"
    if data.startswith(b"\xff\xd8\xff"):
        return "image/jpeg"
    if data.startswith(b"GIF8"):
        return "image/gif"
    if data[:4] == b"RIFF" and data[8:12] == b"WEBP":
        return "image/webp"
    return None


class _PictureBudget:
    """What one SAR may carry. A picture beyond it stays an image block without bytes, so it is reported, not lost."""

    def __init__(self) -> None:
        self.count, self.total = 0, 0

    @property
    def open(self) -> bool:
        return self.count < MAX_IMAGES and self.total < MAX_IMAGES_TOTAL

    def take(self, picture: tuple[bytes, str] | None) -> tuple[bytes | None, str | None]:
        if picture is None or not self.open or len(picture[0]) > MAX_IMAGE_BYTES:
            return None, None
        self.count += 1
        self.total += len(picture[0])
        return picture


def read(file_name: str, content: bytes, deadline: float) -> list[Block]:
    extension = Path(file_name).suffix.lower()
    try:
        if extension == ".pdf":
            return _pdf(content, deadline)
        if extension == ".docx":
            return _docx(content)
        if extension in (".txt", ".md"):
            return _plain(content.decode("utf-8-sig"), extension == ".md")
    except PipelineError:
        raise
    except Exception as error:
        raise PipelineError("Không đọc được SAR. Kiểm tra file hỏng, PDF có mật khẩu hoặc mã hóa UTF-8.") from error
    raise PipelineError("Chỉ hỗ trợ PDF, DOCX, TXT và Markdown.")


# --- PDF -----------------------------------------------------------------------------------------------------------

def _pdf(content: bytes, deadline: float) -> list[Block]:
    blocks: list[Block] = []
    unreadable: list[int] = []
    with pdfplumber.open(io.BytesIO(content)) as pdf, pdfium.PdfDocument(content) as rendered:
        pictures = _picture_boxes(rendered)
        budget, tables_budget = _PictureBudget(), _PictureBudget()
        for index, page in enumerate(pdf.pages):
            if time.monotonic() > deadline:
                raise PipelineError("SAR quá dài để cắt trong thời gian cho phép. Hãy tách SAR thành nhiều file.")
            number = index + 1
            tables = [t for t in page.find_tables() if _tabular(t.extract())]
            regions = [t.bbox for t in tables] + pictures[index]
            words = page.filter(lambda o: o.get("object_type") != "char" or not _inside(o, regions))
            lines = [line for line in words.extract_text_lines(strip=True) if line["text"].strip()]
            blocks += [Block("text", number, float(line["top"]), line["text"].strip()) for line in lines]
            for table in tables:
                raw = table.extract()
                rows = _rows(raw)
                if rows:
                    # The table as printed, next to its cells: narrow columns break words that only the picture shows whole.
                    picture = tables_budget.take(_crop(rendered[index], _widen(table.bbox, page), float(page.height), 64) if tables_budget.open else None)
                    blocks.append(Block("table", number, float(table.bbox[1]), rows=rows, image=picture[0], content_type=picture[1],
                                        columns=max(len(r) for r in raw)))
            for box in pictures[index]:
                picture = budget.take(_crop(rendered[index], box, float(page.height)) if budget.open else None)
                blocks.append(Block("image", number, box[1], image=picture[0], content_type=picture[1]))
            if not lines and not tables:
                unreadable.append(number)
            page.flush_cache()
    if unreadable:
        blocks += _ocr(content, unreadable, deadline)
    blocks = _without_page_furniture(blocks)
    blocks.sort(key=lambda b: b.position)
    _mark_continued_tables(blocks)
    return blocks


def _widen(box, page) -> tuple[float, float, float, float]:
    # Two points of margin, so the border lines are in the picture.
    left, top, right, bottom = (float(v) for v in box)
    return max(0.0, left - 2), max(0.0, top - 2), min(float(page.width), right + 2), min(float(page.height), bottom + 2)


def _inside(o: dict, regions: list[tuple[float, float, float, float]]) -> bool:
    x, y = (o["x0"] + o["x1"]) / 2, (o["top"] + o["bottom"]) / 2
    return any(x0 <= x <= x1 and top <= y <= bottom for x0, top, x1, bottom in regions)


def _tabular(rows: list[list[str | None]]) -> bool:
    # A one-column frame around a paragraph (often used for requirement headings) is text, not a table.
    filled = sum(1 for row in rows for cell in row if cell and cell.strip())
    return len(rows) >= 2 and max((len(r) for r in rows), default=0) >= 2 and filled >= 3


def _rows(raw: list[list[str | None]]) -> list[list[str]]:
    rows = [[re.sub(r"\s+", " ", cell or "").strip()[:MAX_CELL] for cell in row[:MAX_TABLE_COLUMNS]] for row in raw[:MAX_TABLE_ROWS]]
    rows = [row for row in rows if any(row)]
    if not rows:
        return []
    width = max(len(r) for r in rows)
    rows = [r + [""] * (width - len(r)) for r in rows]
    keep = [c for c in range(width) if any(r[c] for r in rows)]
    return [[r[c] for c in keep] for r in rows]


def _picture_boxes(pdf) -> list[list[tuple[float, float, float, float]]]:
    """Images per page as (left, top, right, bottom) from the page top; decoration (logo, header band) left out."""
    pages: list[list[tuple[float, float, float, float]]] = []
    for index in range(len(pdf)):
        page = pdf[index]
        try:
            width, height = page.get_size()
            boxes = []
            for image in page.get_objects(filter=[pdfium_c.FPDF_PAGEOBJ_IMAGE], max_depth=3):
                left, bottom, right, top = image.get_bounds()
                share = max(0.0, right - left) * max(0.0, top - bottom) / max(width * height, 1.0)
                if MIN_IMAGE <= share <= MAX_IMAGE:
                    boxes.append((max(0.0, left), max(0.0, height - top), min(width, right), min(height, height - bottom)))
            pages.append(boxes)
        finally:
            page.close()
    key = lambda box: tuple(round(v / 10) for v in box)  # noqa: E731
    seen = Counter(k for boxes in pages for k in {key(b) for b in boxes})
    repeated = {k for k, n in seen.items() if len(pages) >= 4 and n >= max(3, 0.3 * len(pages))}
    return [[b for b in boxes if key(b) not in repeated] for boxes in pages]


def _crop(page, box: tuple[float, float, float, float], height: float, colours: int | None = None) -> tuple[bytes, str] | None:
    left, top, right, bottom = box
    width = page.get_width()
    try:
        picture = page.render(scale=2, crop=(left, height - bottom, width - right, top)).to_pil()
        picture.thumbnail((MAX_IMAGE_SIDE, MAX_IMAGE_SIDE))
        # A printed table needs few colours; its PNG is then several times smaller.
        return _encode(picture.convert("RGB").quantize(colours) if colours else picture)
    except Exception:  # One damaged picture is reported by the cut; it never fails the SAR.
        return None
    finally:
        page.close()


def _encode(picture) -> tuple[bytes, str] | None:
    buffer = io.BytesIO()
    picture.save(buffer, "PNG", optimize=True)
    if buffer.tell() <= MAX_IMAGE_BYTES:
        return buffer.getvalue(), "image/png"
    buffer = io.BytesIO()
    picture.convert("RGB").save(buffer, "JPEG", quality=80)
    return (buffer.getvalue(), "image/jpeg") if buffer.tell() <= MAX_IMAGE_BYTES else None


def _ocr(content: bytes, pages: list[int], deadline: float) -> list[Block]:
    # Scanned pages: the SV5 extractor OCRs what has no text layer; its "Trang N" parts are taken for those pages only.
    wanted = set(pages)
    parts, _ = extract_text("sar.pdf", content, deadline)
    blocks = []
    for part in parts:
        match = re.match(r"^Trang (\d+)$", str(part.get("locator") or ""))
        if match and int(match.group(1)) in wanted:
            number = int(match.group(1))
            lines = [line.strip() for line in str(part.get("text") or "").split("\n") if line.strip()]
            blocks += [Block("text", number, float(i), line) for i, line in enumerate(lines)]
    return blocks


def _without_page_furniture(blocks: list[Block]) -> list[Block]:
    """Page numbers and running headers/footers: text at the top or bottom edge of a page that repeats across pages."""
    by_page: dict[int, list[Block]] = {}
    for block in blocks:
        if block.kind == "text":
            by_page.setdefault(block.page, []).append(block)
    if len(by_page) < 2:
        return blocks
    edges: dict[int, set[int]] = {}
    for page, lines in by_page.items():
        lines.sort(key=lambda b: b.top)
        edges[page] = {id(b) for b in lines[:rules.PAGE_EDGE] + lines[-rules.PAGE_EDGE:]}
    seen = Counter(key for page, lines in by_page.items() for key in {rules._edge_key(b.text) for b in lines if id(b) in edges[page]})
    running = {key for key, n in seen.items() if n >= max(3, 0.3 * len(by_page))}
    drop = {id(b) for page, lines in by_page.items() for b in lines
            if id(b) in edges[page] and (rules._PAGE_NUMBER.match(b.text) or rules._edge_key(b.text) in running)}
    return [b for b in blocks if id(b) not in drop]


def _mark_continued_tables(blocks: list[Block]) -> None:
    """A table broken by a page break: same columns on the next page with nothing in between. Each page keeps its own cells
    and its own picture (a row may itself be broken by the page), so nothing is guessed."""
    for previous, block in zip(blocks, blocks[1:]):
        if block.kind == previous.kind == "table" and previous.page + 1 == block.page and previous.columns == block.columns:
            block.continued = True


# --- DOCX ----------------------------------------------------------------------------------------------------------

def _docx(content: bytes) -> list[Block]:
    with ZipFile(io.BytesIO(content)) as archive:
        entry = archive.getinfo("word/document.xml")
        if entry.file_size > 16 * 1024 * 1024:
            raise PipelineError("Nội dung DOCX giải nén vượt 16 MB.")
        document = ElementTree.fromstring(archive.read(entry))
        links = _relationships(archive)
        levels = _heading_styles(archive)
        budget = _PictureBudget()
        blocks: list[Block] = []

        def add(kind: str, **values) -> None:
            blocks.append(Block(kind, 0, float(len(blocks)), **values))

        def walk(parent) -> None:
            for child in parent:
                if child.tag == _W + "p":
                    text = _paragraph_text(child).strip()
                    if text:
                        add("text", text=text, level=_paragraph_level(child, levels), paragraph=True)
                    for blip in child.iter(_A + "blip"):
                        target = links.get(blip.get(_R + "embed") or "")
                        if not target:
                            continue
                        picture = None
                        if budget.open and archive.getinfo(target).file_size <= MAX_IMAGE_BYTES:
                            data = archive.read(target)
                            content_type = picture_type(data)
                            picture = (data, content_type) if content_type else None
                        image, content_type = budget.take(picture)
                        add("image", image=image, content_type=content_type)
                elif child.tag == _W + "tbl":
                    cells = [row.findall(_W + "tc") for row in child.findall(_W + "tr")]
                    raw = [[_cell_text(cell) for cell in row] for row in cells]
                    if _tabular(raw):
                        add("table", rows=_rows(raw))
                    else:  # a frame around paragraphs (often a boxed requirement heading) is text, headings included
                        for row in cells:
                            for cell in row:
                                walk(cell)
                elif child.tag == _W + "sdt":  # content controls, e.g. the table of contents
                    content_node = child.find(_W + "sdtContent")
                    if content_node is not None:
                        walk(content_node)

        body = document.find(_W + "body")
        if body is not None:
            walk(body)
        return blocks


def _relationships(archive: ZipFile) -> dict[str, str]:
    try:
        rels = ElementTree.fromstring(archive.read("word/_rels/document.xml.rels"))
    except KeyError:
        return {}
    links = {}
    for rel in rels.iter(_REL + "Relationship"):
        target = rel.get("Target") or ""
        if rel.get("TargetMode") != "External" and target:
            path = target.lstrip("/") if target.startswith("/") else f"word/{target}"
            if path in archive.namelist():
                links[rel.get("Id") or ""] = path
    return links


def _heading_styles(archive: ZipFile) -> dict[str, int]:
    """Style id → heading level (1-based), from outline levels or "heading N" names, following basedOn."""
    try:
        styles = ElementTree.fromstring(archive.read("word/styles.xml"))
    except KeyError:
        return {}
    own: dict[str, int | None] = {}
    based: dict[str, str] = {}
    for style in styles.iter(_W + "style"):
        style_id = style.get(_W + "styleId") or ""
        level = None
        outline = style.find(f"{_W}pPr/{_W}outlineLvl")
        name = style.find(_W + "name")
        if outline is not None and (outline.get(_W + "val") or "").isdigit():
            level = int(outline.get(_W + "val")) + 1
        elif name is not None and (m := re.match(r"^heading\s*(\d)$", (name.get(_W + "val") or "").strip(), re.IGNORECASE)):
            level = int(m.group(1))
        own[style_id] = level if level and level <= 9 else None
        if (parent := style.find(_W + "basedOn")) is not None:
            based[style_id] = parent.get(_W + "val") or ""
    resolved: dict[str, int] = {}
    for style_id in own:
        current, depth = style_id, 0
        while current and depth < 10 and own.get(current) is None:
            current, depth = based.get(current, ""), depth + 1
        if current and own.get(current):
            resolved[style_id] = own[current]
    return resolved


def _paragraph_level(paragraph, levels: dict[str, int]) -> int | None:
    properties = paragraph.find(_W + "pPr")
    if properties is None:
        return None
    outline = properties.find(_W + "outlineLvl")
    if outline is not None and (outline.get(_W + "val") or "").isdigit():
        value = int(outline.get(_W + "val")) + 1
        return value if value <= 9 else None
    style = properties.find(_W + "pStyle")
    return levels.get(style.get(_W + "val") or "") if style is not None else None


def _paragraph_text(paragraph) -> str:
    return "".join((node.text or "") if node.tag == _W + "t" else "\t" if node.tag == _W + "tab" else "\n" if node.tag == _W + "br" else ""
                   for node in paragraph.iter())


def _cell_text(cell) -> str:
    return "\n".join(t for t in (_paragraph_text(p).strip() for p in cell.iter(_W + "p")) if t)


# --- TXT / Markdown ------------------------------------------------------------------------------------------------

def _plain(text: str, markdown: bool) -> list[Block]:
    blocks: list[Block] = []
    lines = text.splitlines()
    i = 0
    while i < len(lines):
        line = lines[i].strip()
        if markdown and line.startswith("|"):
            table: list[list[str]] = []
            while i < len(lines) and lines[i].strip().startswith("|"):
                row = lines[i].strip()
                if not _MD_RULE.match(row):
                    table.append([cell.strip() for cell in row.strip("|").split("|")])
                i += 1
            rows = _rows(table)
            if rows:
                blocks.append(Block("table", 0, float(len(blocks)), rows=rows))
            continue
        heading = _MD_HEADING.match(line) if markdown else None
        if heading:
            blocks.append(Block("text", 0, float(len(blocks)), heading.group(2), level=len(heading.group(1)), paragraph=True))
        elif line:
            blocks.append(Block("text", 0, float(len(blocks)), line))
        elif blocks and blocks[-1].kind != "break":
            blocks.append(Block("break", 0, float(len(blocks))))
        i += 1
    return blocks
