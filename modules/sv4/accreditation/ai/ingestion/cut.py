"""Step 4 of the SAR flow: cut the content at the confirmed outline into sections of typed blocks.

Every block belongs to the last outline node that starts before it. Confirmed kinds decide where it goes:
"requirement"/"criterion" open (or continue) the section of that code, "merge" adds to the section above, "none"
drops the content (overview, analysis, appendices). The heading lines themselves are not body text.
Tables keep their cells (and, from a PDF, a picture of the table as printed) and images stay pictures; the section text (for the AI and search) carries a marker per
table/image, and a table's rows as "|"-separated lines, so the AI can still read figures from a table.
"""
import base64
import bisect
import re
import unicodedata

from . import sections as rules
from .layout import Block

TOLERANCE = 6.0  # points: a bookmark points a little above or below its heading line
MAX_TABLE_ROWS_IN_TEXT = 60
KINDS = ("requirement", "criterion", "merge", "none")


def _letters(text: str) -> str:
    return re.sub(r"[\W_]+", "", unicodedata.normalize("NFC", text.casefold()))


def _resolve(nodes: list[dict], blocks: list[Block]) -> None:
    """A node that only knows its page starts at the line repeating its title (else at the top of the page)."""
    by_page: dict[int, list[Block]] = {}
    for block in blocks:
        if block.kind == "text":
            by_page.setdefault(block.page, []).append(block)
    for node in nodes:
        if node.get("top") is not None:
            continue
        title = _letters(node["title"])[:60]
        line = next((b for b in by_page.get(node["page"], []) if title and (title.startswith(_letters(b.text)[:60]) or
                                                                         _letters(b.text).startswith(title))), None)
        node["top"] = line.top if line else 0.0


def _strip_heading(node: dict, blocks: list[Block]) -> list[Block]:
    title, seen = _letters(node["title"]), ""
    for i, block in enumerate(blocks[:4]):
        if block.kind != "text":
            return blocks[i:]
        candidate = seen + _letters(block.text)
        if candidate and title.startswith(candidate):
            seen = candidate
            continue
        if title and candidate.startswith(title):  # the heading line, perhaps with a trailing mark the bookmark lacks
            return blocks[i + 1:] if len(candidate) - len(title) < 4 else blocks[i:] if seen else blocks
        return blocks[i:] if seen or i else blocks
    return blocks[len(blocks[:4]):] if seen else blocks


def cut(blocks: list[Block], nodes: list[dict], requirement_codes: set[str]) -> tuple[list[dict], str | None]:
    nodes = [dict(n) for n in nodes if n.get("kind") in KINDS]
    _resolve(nodes, blocks)
    nodes.sort(key=lambda n: (n["page"], n["top"], n["ordinal"]))
    # PDF positions are points (a bookmark may sit a little off its line); elsewhere they are block indexes.
    starts = [(n["page"], n["top"] - (TOLERANCE if n["page"] else 0.5)) for n in nodes]
    owned: list[list[Block]] = [[] for _ in nodes]
    for block in blocks:
        index = bisect.bisect_right(starts, block.position) - 1
        if index >= 0:  # text before the first node (cover, contents) belongs to no one
            owned[index].append(block)

    groups: dict[tuple[str, str | None], dict] = {}
    last: dict | None = None
    for node, mine in zip(nodes, owned):
        kind = node["kind"]
        if kind in ("requirement", "criterion"):
            key = (str(node["criterionCode"]), node.get("requirementCode") if kind == "requirement" else None)
            last = groups.setdefault(key, {"key": key, "heading": node["title"], "blocks": []})
            last["blocks"] += _strip_heading(node, mine)
        elif kind == "merge" and last is not None:
            last["blocks"] += mine  # a caption or sub-heading stays as text of the section above
        elif kind == "none":
            last = None

    full = rules._full_width([b.text for b in blocks if b.kind == "text" and b.page])
    counters = {"table": 0, "image": 0, "lost": 0}
    sections = []
    for group in sorted((g for g in groups.values() if g["blocks"]), key=lambda g: g["blocks"][0].position):
        section = _section(group, full, counters)
        if section["blocks"]:
            section["ordinal"] = len(sections) + 1
            sections.append(section)

    warnings = []
    missing = sorted(requirement_codes - {s["requirementCode"] for s in sections}, key=lambda c: tuple(int(x) for x in c.split(".")))
    if missing:
        warnings.append(f"Không có nội dung cho {len(missing)} tiêu chí: {', '.join(missing[:20])}{'…' if len(missing) > 20 else ''}.")
    if counters["lost"]:
        warnings.append(f"{counters['lost']} hình quá lớn hoặc có định dạng không hiển thị được nên không cắt ra được; xem trong bản gốc.")
    return sections, " ".join(warnings) or None


def _section(group: dict, full: int, counters: dict[str, int]) -> dict:
    out: list[dict] = []
    text: list[str] = []
    pending: list[str] = []
    locator = group["blocks"][0].locator

    def flush() -> None:
        if pending:
            for paragraph in rules._reflow(pending, full).split("\n"):
                if paragraph.strip():
                    out.append({"kind": "text", "text": paragraph, "locator": locator})
                    text.append(paragraph)
            pending.clear()

    for block in group["blocks"]:
        if block.kind == "text" and not block.paragraph:
            if not pending:
                locator = block.locator
            pending.append(block.text)
            continue
        if block.kind == "break":
            pending.append("")
            continue
        flush()
        locator = block.locator
        if block.kind == "text":
            out.append({"kind": "text", "text": block.text, "locator": locator})
            text.append(block.text)
        elif block.kind == "table":
            continued = block.continued and any(b["kind"] == "table" for b in out)
            counters["table"] += 0 if continued else 1
            label = f"Bảng {counters['table']}" + (" (tiếp)" if continued else "")
            out.append({"kind": "table", "label": label, "rows": block.rows, "locator": locator, "contentType": block.content_type,
                        "image": base64.b64encode(block.image).decode() if block.image else None})
            text.append(f"⟦{label}⟧")
            text += ["| " + " | ".join(row) + " |" for row in block.rows[:MAX_TABLE_ROWS_IN_TEXT]]
        elif block.kind == "image" and not block.image:
            # A picture that could not be cut out (too large, or a format browsers do not show) is said, not lost.
            counters["lost"] += 1
            marker = f"⟦Hình không cắt ra được – xem bản gốc, {locator}⟧"
            out.append({"kind": "text", "text": marker, "locator": locator})
            text.append(marker)
        elif block.kind == "image":
            counters["image"] += 1
            label = f"Hình {counters['image']}"
            out.append({"kind": "image", "label": label, "contentType": block.content_type, "locator": locator,
                        "image": base64.b64encode(block.image or b"").decode()})
            text.append(f"⟦{label}⟧")
    flush()
    first, last = group["blocks"][0].locator, group["blocks"][-1].locator
    criterion, requirement = group["key"]
    return {"criterionCode": criterion, "requirementCode": requirement, "heading": group["heading"], "text": "\n".join(text),
            "blocks": out, "locatorStart": first, "locatorEnd": last if last != first else None,
            "figureCount": sum(1 for b in out if b["kind"] == "image"),
            "tableCount": sum(1 for b in out if b["kind"] == "table" and not b["label"].endswith("(tiếp)"))}
