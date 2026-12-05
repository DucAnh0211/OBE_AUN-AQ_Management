"""Step 2 of the SAR flow: suggest, for every outline node, where it belongs in AUN-QA. A person confirms each one.

Kinds: "requirement" (one AUN requirement, e.g. 4.2), "criterion" (the introduction of a criterion), "merge" (belongs to
the node above, e.g. a "Bảng 8.1.2" bookmark) and "none" (outside the criteria: overview, analysis, appendices).
Rules, no LLM: a code in the title ("TIÊU CHUẨN 4", "2.4.2." under it, "Tiêu chí 4.2"), then how closely the title
repeats a requirement statement (SARs usually copy the requirement as its heading).
"""
import re
import unicodedata

from . import sections as rules

HIGH = 0.8
_NUMBERED_CRITERION = re.compile(r"^\s*(?:[\d.]+\s+)?(?:tiêu\s*(?:chuẩn|chí)|criterion|standard)\s+(\d{1,2})(?!\.?\d)", re.IGNORECASE)
_CAPTION = re.compile(r"^\s*(bảng|hình|biểu\s*đồ|sơ\s*đồ|table|figure|chart)\s+\d", re.IGNORECASE)


def _words(text: str) -> list[str]:
    text = unicodedata.normalize("NFC", text.casefold())
    return re.findall(r"[^\W\d_]+", text)


def _pairs(text: str) -> set[tuple[str, str]]:
    words = _words(text)
    return set(zip(words, words[1:]))


def similarity(title: str, statement: str) -> float:
    """Share of the title's word pairs found in the statement (bookmarks are often cut short, statements are not)."""
    a, b = _pairs(title), _pairs(statement)
    return len(a & b) / len(a) if a and b else 0.0


def _strip_code(title: str) -> str:
    """The words of a heading: without its outline number and without "Tiêu chuẩn 4:" / "Tiêu chí 4.2."."""
    title = re.sub(r"^\s*[\d.]+\s*", "", title)
    return re.sub(r"^\s*(?:tiêu\s*(?:chuẩn|chí)|criterion|standard|requirement|yêu\s*cầu)\s+\d+(?:\.\d+)?\s*[.:\-–—)]?", "", title, flags=re.IGNORECASE)


def suggest(nodes: list[dict], framework: list[dict]) -> str | None:
    """Adds node["suggestion"] = {kind, criterionCode, requirementCode, confidence, reason}. Returns a warning or None."""
    criteria = {c["code"]: [r["code"] for r in c["requirements"]] for c in framework}
    statements = {r["code"]: " ".join(s for s in (r.get("statement"), r.get("statementEn")) if s) for c in framework for r in c["requirements"]}
    titles = {c["code"]: " ".join(s for s in (c.get("title"), c.get("titleEn")) if s) for c in framework}
    criterion_codes, requirement_codes = set(criteria), set(statements)
    bare = not any((found := rules._criterion(n["title"], criterion_codes)) and found[1] for n in nodes)
    current: str | None = None
    outline: str | None = None
    outside = True  # before the first criterion, or after a part heading
    foreign = []
    for node in nodes:
        title = node["title"]
        found = rules._criterion(title, criterion_codes)
        if not found and (m := _NUMBERED_CRITERION.match(title)) and m.group(1) not in criterion_codes:
            foreign.append(m.group(1))  # a criterion number the framework does not have
        if found:
            current, outline, outside = found[0], found[1], False
            words = _strip_code(title)
            agrees = not _pairs(words) or not titles.get(current) or similarity(words, titles[current]) >= 0.3
            node["suggestion"] = _make("criterion", current, None, 0.95 if _pairs(words) and agrees else 0.85 if agrees else 0.6,
                                       f"Tiêu đề ghi tiêu chuẩn {current}" + ("" if agrees else "; nhưng tên khác tên tiêu chuẩn trong bộ AUN-QA"))
            continue
        if rules._part(title):
            current, outline, outside = None, None, True
            node["suggestion"] = _make("none", None, None, 0.9, "Tiêu đề phần ngoài các tiêu chí (tổng quan, phân tích, phụ lục)")
            continue
        if _CAPTION.match(title):
            node["suggestion"] = _make("none" if outside else "merge", None, None, 0.9,
                                       "Chú thích bảng/hình: thuộc mục phía trên" if not outside else "Chú thích bảng/hình ngoài phần tiêu chí")
            continue
        requirement = None
        if current and outline:
            requirement = rules._outlined_requirement(title, outline, current, requirement_codes)
        requirement = requirement or rules._requirement(title, requirement_codes, current, bare)
        if requirement:
            current, outside = requirement[0], False
            words = _strip_code(title)
            score = similarity(words, statements.get(requirement[1], ""))
            silent = not _pairs(words)  # "Tiêu chí 4.2" alone: the code is all there is to go by
            confidence = 0.95 if score >= 0.25 else 0.85 if score >= 0.1 or silent else 0.65
            reason = f"Số mục ứng với tiêu chí {requirement[1]}" + ("" if score >= 0.1 or silent else "; nội dung tiêu đề khác câu chữ của tiêu chí")
            node["suggestion"] = _make("requirement", requirement[0], requirement[1], confidence, reason)
            continue
        if outside:
            node["suggestion"] = _make("none", None, None, 0.7 if current is None else 0.6, "Nằm ngoài phần tiêu chí AUN-QA")
            continue
        # Inside a criterion without a code: the closest requirement statement, or part of the node above.
        best_code, best = None, 0.0
        for code in criteria.get(current or "", []):
            score = similarity(title, statements.get(code, ""))
            if score > best:
                best_code, best = code, score
        if best_code and best >= 0.5:
            node["suggestion"] = _make("requirement", current, best_code, round(min(0.9, best), 2),
                                       f"Tiêu đề gần với câu chữ của tiêu chí {best_code}")
        else:
            node["suggestion"] = _make("merge", None, None, 0.6, "Mục con không có mã tiêu chí: gộp vào mục phía trên")
    if foreign:
        for node in nodes:  # another framework version: its numbers prove nothing, so nothing is accepted in bulk
            node["suggestion"]["confidence"] = min(node["suggestion"]["confidence"], 0.6)
        return (f"SAR có tiêu chuẩn số {', '.join(sorted(set(foreign), key=int))} không có trong bộ AUN-QA của đợt này. "
                "Có thể SAR viết theo phiên bản AUN-QA khác (ví dụ v3 có 11 tiêu chuẩn).")
    return None


def _make(kind: str, criterion: str | None, requirement: str | None, confidence: float, reason: str) -> dict:
    return {"kind": kind, "criterionCode": criterion, "requirementCode": requirement, "confidence": round(confidence, 2), "reason": reason}
