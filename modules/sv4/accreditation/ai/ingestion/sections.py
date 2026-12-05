"""Heading and text rules of a SAR, shared by the outline (step 1), the suggested mapping (step 2) and the cut (step 4).

Two numbering styles are recognised:
- codes, with or without a keyword: "Tiêu chuẩn 4. Đánh giá người học", "Tiêu chí 4: ..." (some schools call the AUN
  criterion so), "Criterion 4", "Tiêu chí 4.2: ..." or "4.2. Các quy định ...";
- chapter outline numbers (the common Vietnamese SAR template): "2.4. TIÊU CHUẨN 4: ĐÁNH GIÁ ..." opens criterion 4,
  and "2.4.2. Các quy định ..." under it is requirement 4.2.
A SAR that numbers its criteria by outline uses bare "N.M" for its own chapters ("1.1. TÓM TẮT BÁO CÁO",
"3.1. NHỮNG ĐIỂM MẠNH"), so there bare codes are not taken as requirements. An upper-case part heading
("PHẦN 3 - PHÂN TÍCH ĐIỂM MẠNH", "PHỤ LỤC") is outside the criteria. Table-of-contents lines (ending with a page
number) are not headings.

Text is made readable without changing a word: lines wrapped by the page width are joined into paragraphs.
"""
import re

_CRITERION = re.compile(
    r"^\s*(?:(?P<outline>\d{1,2}(?:\.\d{1,2}){0,2})\.?\s+)?(?:tiêu\s*(?:chuẩn|chí)|tieu\s*(?:chuan|chi)|criterion|standard)\s+(?P<code>\d{1,2})(?!\.\d)"
    r"\s*(?:[.:\-–—)]|$)(?P<rest>.*)$", re.IGNORECASE)
_REQUIREMENT = re.compile(
    r"^\s*(?P<kw>(?:tiêu\s*(?:chí|chuẩn)|tieu\s*(?:chi|chuan)|criterion|standard|requirement|yêu\s*cầu)\s+)?(?P<c>\d{1,2})\.(?P<r>\d{1,2})(?!\.?\d)\s*[.:\-–—)]?\s*(?P<rest>.*)$",
    re.IGNORECASE)
_OUTLINED_REQUIREMENT = re.compile(r"^(?P<r>\d{1,2})(?!\.?\d)\.?\s*(?P<rest>.*)$")
_PART = re.compile(r"^\s*(?:(?:phần|part|chương|chapter)\s+(?:\d{1,2}|[ivx]{1,5})\b|(?:phụ\s*lục|appendix|appendices)\b)", re.IGNORECASE)
_TOC = re.compile(r"(?:\.{3,}|…{2,}|_{3,}|\t)\s*\d{1,4}\s*$|\s\d{1,4}\s*$")
_PAGE_NUMBER = re.compile(r"^(?:trang|page)?\s*[-–—]?\s*\d{1,4}\s*[-–—]?(?:\s*/\s*\d{1,4})?$", re.IGNORECASE)
_LIST_ITEM = re.compile(r"^(?:[-–—•●○◦▪■□✓+*]\s*|\d{1,2}[.)]\s|[a-zđ][.)]\s|\((?:\d{1,2}|[a-zđ])\)\s|[ivx]{1,4}[.)]\s)", re.IGNORECASE)
_SENTENCE_END = re.compile(r"[.!?…:;][\"”’)\]]*$")
MAX_HEADING = 400
MAX_PART_HEADING = 160
PAGE_EDGE = 2


def _edge_key(line: str) -> str:
    """Running headers/footers compare without their numbers ("Trang 5" and "Trang 6" are the same footer)."""
    return re.sub(r"\d+", "#", line.casefold())


def _full_width(lines: list[str]) -> int:
    """Length from which a line is taken as wrapped by the page width rather than ended by its writer."""
    lengths = sorted(len(line) for line in lines if len(line) >= 25)
    return max(40, int(lengths[int(0.9 * (len(lengths) - 1))] * 0.8)) if lengths else 10_000


def _continues(previous: str, line: str, full: int) -> bool:
    if _LIST_ITEM.match(line) or _SENTENCE_END.search(previous):
        return False
    return line[:1].islower() or len(previous) >= full


def _reflow(lines: list[str], full: int) -> str:
    """Wrapped lines joined into paragraphs, one per line of the result; an empty line always ends a paragraph."""
    paragraphs: list[str] = []
    previous = ""
    for line in lines:
        if not line:
            previous = ""
        elif previous and paragraphs and _continues(previous, line, full):
            paragraphs[-1] = f"{paragraphs[-1]} {line}"
            previous = line
        else:
            paragraphs.append(line)
            previous = line
    return "\n".join(paragraphs).strip()


def _toc_entry(title: str) -> bool:
    # Checked on the words after the code: "Tiêu chuẩn 1" itself ends with a number but is a real heading.
    return bool(title.strip()) and bool(_TOC.search(title))


def _criterion(line: str, criteria: set[str]) -> tuple[str, str | None] | None:
    """(criterion code, outline prefix such as "2.4" or None)."""
    m = _CRITERION.match(line)
    code = str(int(m.group("code"))) if m else None
    if not m or code not in criteria or len(line) > MAX_HEADING or _toc_entry(m.group("rest")):
        return None
    return code, m.group("outline")


def _part(line: str) -> bool:
    # Upper case only: "Phần 1 – Kiến thức đại cương" inside a criterion is body text, "PHẦN 3 - PHÂN TÍCH" is a part.
    return len(line) <= MAX_PART_HEADING and line == line.upper() and bool(_PART.match(line))


def _outlined_requirement(line: str, outline: str, criterion: str, requirements: set[str]) -> tuple[str, str] | None:
    """ "2.4.2. Các quy định ..." under "2.4. TIÊU CHUẨN 4" is requirement 4.2."""
    if not line.startswith(outline + ".") or len(line) > MAX_HEADING:
        return None
    m = _OUTLINED_REQUIREMENT.match(line[len(outline) + 1:])
    if not m or not m.group("rest")[:1].isalpha() or _toc_entry(m.group("rest")):
        return None
    code = f"{criterion}.{int(m.group('r'))}"
    return (criterion, code) if code in requirements else None


def _requirement(line: str, requirements: set[str], current: str | None, bare: bool) -> tuple[str, str] | None:
    m = _REQUIREMENT.match(line)
    if not m or len(line) > MAX_HEADING or _toc_entry(m.group("rest")):
        return None
    code = f"{int(m.group('c'))}.{int(m.group('r'))}"
    if code not in requirements:
        return None
    criterion = str(int(m.group("c")))
    rest = m.group("rest").strip()
    if m.group("kw"):
        # An explicit keyword may open a later criterion but never jump backwards.
        if current is not None and int(criterion) < int(current):
            return None
    else:
        # A bare "4.2 ..." must start a sentence and stay inside the current criterion; "4.5 điểm" is not a heading.
        if not bare or not rest[:1].isalpha() or not rest[:1].isupper():
            return None
        if current is not None and criterion != current:
            return None
    return criterion, code


def scan(lines: list[str], criteria: dict[str, list[str]]) -> dict[int, tuple[str, str | None] | None]:
    """Heading lines by index: (criterion code, requirement code or None), or None for a part heading.

    Builds the outline of a SAR that has none (no bookmarks, no heading styles).
    """
    criterion_codes = set(criteria)
    requirement_codes = {r for codes in criteria.values() for r in codes}
    # Decided on the whole SAR first: the chapter numbers of its introduction come before its first criterion.
    bare = not any((found := _criterion(line, criterion_codes)) and found[1] for line in lines if line)
    events: dict[int, tuple[str, str | None] | None] = {}
    criterion: str | None = None
    outline: str | None = None
    for index, line in enumerate(lines):
        if not line:
            continue
        if _part(line):
            events[index] = None
            continue
        found_criterion = _criterion(line, criterion_codes)
        found_requirement = None
        if not found_criterion:
            if outline and criterion:
                found_requirement = _outlined_requirement(line, outline, criterion, requirement_codes)
            found_requirement = found_requirement or _requirement(line, requirement_codes, criterion, bare)
        if found_criterion:
            criterion, outline = found_criterion
            events[index] = (criterion, None)
        elif found_requirement:
            criterion = found_requirement[0]
            events[index] = found_requirement
    return events
