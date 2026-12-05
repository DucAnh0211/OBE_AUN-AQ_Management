"""Step 1 of the SAR flow: the document's own outline, before any content is cut.

Sources, most reliable first: PDF bookmarks (Word writes them from its headings), DOCX heading styles, Markdown
headings; without any, heading lines detected by numbering ("Tiêu chuẩn 4", "2.4.2."). Each node carries its position
so the content can later be cut exactly at its start.
"""
from pathlib import Path

import pypdfium2 as pdfium
import pypdfium2.raw as pdfium_c

from . import layout, mapping
from . import sections as rules

MIN_NODES = 3
MAX_NODES = 600
MAX_TITLE = 400


def read(file_name: str, content: bytes, framework: list[dict], deadline: float) -> tuple[list[dict], str, str | None]:
    """(nodes with their suggestion, source, warning). A node: ordinal, level, title, page, top (None when only the page
    is known), locator, suggestion.

    The most reliable source wins as soon as it names half of the requirements; a poor one (a few bookmarks, headings for
    the criteria only) is compared with the others and the one naming the most requirements is taken.
    """
    total = sum(len(c["requirements"]) for c in framework)
    best: tuple[int, list[dict], str, str | None] | None = None
    for nodes, source, warning in _candidates(file_name, content, framework, deadline):
        mismatch = mapping.suggest(nodes, framework)
        named = len({n["suggestion"]["requirementCode"] for n in nodes} - {None})
        if best is None or named > best[0]:
            best = named, nodes, source, " ".join(w for w in (warning, mismatch) if w) or None
        if named * 2 >= total:
            break
    if best is None:
        return [], "detected", "Không đọc được mục lục của SAR: không có bookmark, kiểu Heading hay dòng tiêu chuẩn/tiêu chí nào."
    return best[1:]


def _candidates(file_name: str, content: bytes, framework: list[dict], deadline: float):
    if Path(file_name).suffix.lower() == ".pdf":
        nodes = _numbered(_bookmarks(content))
        if len(nodes) >= MIN_NODES:
            yield nodes, "bookmark", None
    blocks = layout.read(file_name, content, deadline)
    nodes = _numbered([_node(b.level, b.text, b) for b in blocks if b.kind == "text" and b.level])
    if len(nodes) >= MIN_NODES:
        yield nodes, "heading", None
    nodes = _numbered(_detected(blocks, {c["code"]: [r["code"] for r in c["requirements"]] for c in framework}))
    if nodes:
        yield nodes, "detected", ("SAR không có mục lục điện tử đủ dùng (bookmark hoặc kiểu Heading); mục lục dưới đây được đoán theo "
                                  "số mục, hãy kiểm tra kỹ khi ghép. Nên tải bản DOCX hoặc PDF xuất từ Word.")


def _node(level: int, title: str, block=None, page: int | None = None, top: float | None = None) -> dict:
    page = block.page if block else page
    top = block.top if block else top
    return {"level": max(1, min(level, 9)), "title": " ".join(title.split())[:MAX_TITLE], "page": page or 0, "top": top,
            "locator": f"Trang {page}" if page else f"Đoạn {int(top or 0) + 1}"}


def _numbered(nodes: list[dict]) -> list[dict]:
    nodes = [n for n in nodes if n["title"]][:MAX_NODES]
    for i, node in enumerate(nodes, 1):
        node["ordinal"] = i
    return nodes


def _bookmarks(content: bytes) -> list[dict]:
    nodes = []
    try:
        with pdfium.PdfDocument(content) as pdf:
            for bookmark in pdf.get_toc(max_depth=9):
                title = (bookmark.get_title() or "").strip()
                dest = bookmark.get_dest()
                if not title or dest is None or dest.get_index() is None:
                    continue
                index = dest.get_index()
                mode, view = dest.get_view()
                top = None
                if mode == pdfium_c.PDFDEST_VIEW_XYZ and len(view) >= 2 and view[1]:
                    page = pdf[index]
                    try:
                        top = max(0.0, page.get_height() - float(view[1]))
                    finally:
                        page.close()
                nodes.append(_node(bookmark.level + 1, title, page=index + 1, top=top))
    except Exception:  # A damaged outline: fall back to headings.
        return []
    return nodes


def _detected(blocks: list, criteria: dict[str, list[str]]) -> list[dict]:
    lines = [b for b in blocks if b.kind == "text"]
    events = rules.scan([b.text for b in lines], criteria)
    nodes = []
    for index, event in sorted(events.items()):
        title = lines[index].text
        # A heading wrapped over two lines is made whole, as the cut later does.
        follower = lines[index + 1].text if index + 1 < len(lines) and index + 1 not in events else ""
        if follower[:1].islower() and not rules._SENTENCE_END.search(title):
            title = f"{title} {follower}"
        level = 1 if event is None or event[1] is None else 2
        nodes.append(_node(level, title, lines[index]))
    return nodes
