"""Layer 2: extract claims from one SAR section with an LLM, then keep only what the text itself supports."""
import re
from typing import Literal

from pydantic import BaseModel, ConfigDict, Field

from .. import llm, settings
from ..errors import SarError, TruncatedError
from ..ingestion import citations
from ..prompts.claims import LMS_TOPICS, PROMPT_VERSION, SYSTEM

WINDOW = 12000
MAX_SECTION = 120_000
MAX_CLAIMS = 40
# How often a window the model cut short is halved and asked again (1 window → at most 4 smaller ones).
MAX_SPLITS = 2
# Bullet glyphs carry no meaning for a claim, but "●" sent gpt-4.1-mini into an endless loop of control characters
# on a real SAR (criterion 6.2 of the HUCE CS report). The model sees a plain dash instead.
_BULLETS = re.compile(r"[●•▪▫◦■□○◆◇❖➢➤►▶✓✔]")
LmsTopic = Literal["plo_catalog", "clo_plo_matrix", "course_list", "assessment_scheme", "outcome_snapshot", "gpa_summary"]


class StrictModel(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)


class RequirementInput(StrictModel):
    code: str = Field(pattern=r"^\d{1,2}\.\d{1,2}$")
    statement: str = Field(min_length=1, max_length=2000)


class ClaimsRequest(StrictModel):
    criterionCode: str = Field(pattern=r"^\d{1,2}$")
    requirementCode: str | None = Field(default=None, pattern=r"^\d{1,2}\.\d{1,2}$")
    heading: str = Field(max_length=500)
    text: str = Field(min_length=1, max_length=MAX_SECTION)
    requirements: list[RequirementInput] = Field(min_length=1, max_length=20)


class LlmClaim(StrictModel):
    text: str
    quote: str
    requirementCodes: list[str]
    citedCodes: list[str]
    lmsTopics: list[LmsTopic]


class LlmClaims(StrictModel):
    claims: list[LlmClaim]


def _norm(value: str) -> str:
    return " ".join(value.split())


def plain(text: str) -> str:
    return _BULLETS.sub("-", text)


def halves(window: str) -> tuple[str, str] | None:
    """Two parts of a window at the paragraph break (or else the space) nearest its middle; None when too short to split."""
    if len(window) < 400:
        return None
    middle, quarter = len(window) // 2, len(window) // 4
    cuts = [i for i, ch in enumerate(window) if ch == "\n" and quarter <= i <= len(window) - quarter] \
        or [i for i, ch in enumerate(window) if ch == " "]
    if not cuts:
        return None
    cut = min(cuts, key=lambda i: abs(i - middle))
    first, second = window[:cut].strip(), window[cut + 1:].strip()
    return (first, second) if first and second else None

def windows(text: str) -> list[str]:
    """Paragraph-aligned slices of at most WINDOW characters."""
    parts, current = [], ""
    for paragraph in text.split("\n"):
        while len(paragraph) > WINDOW:
            if current:
                parts.append(current)
                current = ""
            parts.append(paragraph[:WINDOW])
            paragraph = paragraph[WINDOW:]
        if len(current) + len(paragraph) + 1 > WINDOW and current:
            parts.append(current)
            current = ""
        current = f"{current}\n{paragraph}" if current else paragraph
    if current.strip():
        parts.append(current)
    return [p for p in parts if p.strip()]


def ground(candidate: LlmClaim, window: str, allowed: set[str], fallback: str | None) -> dict | None:
    """Reject anything the window does not literally support: the quote must be verbatim, codes must appear."""
    text, quote = _norm(candidate.text), _norm(candidate.quote)
    if not 8 <= len(text) <= 1000 or not 8 <= len(quote) <= 1000 or quote.casefold() not in _norm(window).casefold():
        return None
    requirements = [c for c in dict.fromkeys(candidate.requirementCodes) if c in allowed]
    if not requirements and fallback:
        requirements = [fallback]
    if not requirements:
        return None
    present = {c.upper() for c in citations.codes(window)}
    cited = [c for c in citations.codes(quote)]
    cited += [c.strip().upper() for c in candidate.citedCodes if c.strip().upper() in present and c.strip().upper() not in cited]
    return {"text": text, "quote": quote, "requirementCodes": requirements, "citedCodes": cited,
            "lmsTopics": list(dict.fromkeys(candidate.lmsTopics))}


def _ask(request: ClaimsRequest, window: str, splits: int = 0) -> list[LlmClaim]:
    """Claims of one window. A window the model cut short is asked again in two halves."""
    try:
        return llm.structured(settings.MODEL, LlmClaims, SYSTEM, {
            "criterion": request.criterionCode, "heading": request.heading, "requirementCode": request.requirementCode,
            "requirements": [r.model_dump() for r in request.requirements], "lmsTopics": LMS_TOPICS, "text": window}).claims
    except TruncatedError:
        parts = halves(window) if splits < MAX_SPLITS else None
        if parts is None:
            raise
        return [claim for part in parts for claim in _ask(request, part, splits + 1)]


def extract(request: ClaimsRequest) -> dict:
    allowed = {r.code for r in request.requirements}
    if request.requirementCode and request.requirementCode not in allowed:
        raise SarError("Mã tiêu chí của phần SAR không thuộc danh sách yêu cầu gửi kèm.")
    claims: list[dict] = []
    seen: set[str] = set()
    for window in windows(plain(request.text)):
        # Grounding is against the whole window: a quote found in one of its halves is also found in it.
        for candidate in _ask(request, window):
            claim = ground(candidate, window, allowed, request.requirementCode)
            key = claim["text"].casefold() if claim else None
            if claim and key not in seen:
                seen.add(key)
                claims.append(claim)
            if len(claims) >= MAX_CLAIMS:
                break
        if len(claims) >= MAX_CLAIMS:
            break
    return {"model": settings.MODEL, "promptVersion": PROMPT_VERSION, "claims": claims}
