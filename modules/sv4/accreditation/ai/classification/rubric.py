"""SAR check against the rubric of one AUN-QA requirement: is each checkpoint addressed, partly addressed or missing?

The model must back "addressed"/"partial" with verbatim quotes of the SAR text. A quote that is not in the text is dropped;
a positive verdict left without a quote becomes "unclear" (a person decides). The rubric is the project's own
decomposition of the official statements (see the seed of aun_requirement_checkpoints), not an AUN document.
"""
from typing import Literal

from pydantic import BaseModel, ConfigDict, Field

from .. import llm, settings
from ..errors import SarError, TruncatedError
from ..prompts.rubric import PROMPT_VERSION, SYSTEM
from .claims import MAX_SECTION, MAX_SPLITS, _norm, halves, plain, windows

MAX_QUOTES = 3
# missing < unclear (the model said yes without a quote) < partial < addressed: a long section split into windows keeps the
# best verdict any window gives, with the quotes of the windows that gave a positive one.
RANK = {"missing": 0, "unclear": 1, "partial": 2, "addressed": 3}


class StrictModel(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)


class CheckpointInput(StrictModel):
    code: str = Field(pattern=r"^\d{1,2}\.\d{1,2}\.[a-z]$")
    text: str = Field(min_length=1, max_length=600)
    questions: list[str] = Field(default_factory=list, max_length=12)


class RubricRequest(StrictModel):
    requirementCode: str = Field(pattern=r"^\d{1,2}\.\d{1,2}$")
    statement: str = Field(min_length=1, max_length=2000)
    heading: str = Field(max_length=500)
    text: str = Field(min_length=1, max_length=MAX_SECTION)
    checkpoints: list[CheckpointInput] = Field(min_length=1, max_length=12)


class LlmFinding(StrictModel):
    code: str
    status: Literal["addressed", "partial", "missing"]
    rationale: str
    quotes: list[str]


class LlmRubric(StrictModel):
    findings: list[LlmFinding]


def grounded(quotes: list[str], window: str) -> tuple[list[str], int]:
    """Quotes found verbatim (whitespace and case aside) in the window, and how many were not."""
    haystack = _norm(window).casefold()
    kept, dropped = [], 0
    for quote in quotes:
        text = _norm(quote)
        if 8 <= len(text) <= 600 and text.casefold() in haystack:
            if text not in kept:
                kept.append(text)
        else:
            dropped += 1
    return kept, dropped


def _ask(request: RubricRequest, window: str, splits: int = 0) -> list[tuple[LlmFinding, str]]:
    """Findings of one window, each with the text it must be grounded in. A window the model cut short is asked in halves."""
    try:
        result = llm.structured(settings.MODEL, LlmRubric, SYSTEM, {
            "requirementCode": request.requirementCode, "statement": request.statement, "heading": request.heading,
            "checkpoints": [c.model_dump() for c in request.checkpoints], "text": window})
        return [(f, window) for f in result.findings]
    except TruncatedError:
        parts = halves(window) if splits < MAX_SPLITS else None
        if parts is None:
            raise
        return [found for part in parts for found in _ask(request, part, splits + 1)]


def check(request: RubricRequest) -> dict:
    codes = [c.code for c in request.checkpoints]
    if len(set(codes)) != len(codes) or any(not c.startswith(request.requirementCode + ".") for c in codes):
        raise SarError("Ý kiểm tra không thuộc yêu cầu được chấm.")
    best: dict[str, dict] = {}
    dropped = 0
    for window in windows(plain(request.text)):
        for finding, source in _ask(request, window):
            if finding.code not in codes:
                continue
            quotes, bad = grounded(finding.quotes, source)
            dropped += bad
            status, rationale = finding.status, _norm(finding.rationale)
            if status in ("addressed", "partial") and not quotes:
                status, rationale = "unclear", f"AI không dẫn được câu nguyên văn trong SAR làm căn cứ. {rationale}"
            if status == "missing":
                quotes = []
            rationale = rationale.strip()[:600]
            current = best.get(finding.code)
            if current is None or RANK[status] > RANK[current["status"]]:
                best[finding.code] = {"status": status, "rationale": rationale,
                                      "quotes": quotes[:MAX_QUOTES] if status != "unclear" else []}
            elif RANK[status] == RANK[current["status"]] and status in ("addressed", "partial"):
                current["quotes"] = list(dict.fromkeys(current["quotes"] + quotes))[:MAX_QUOTES]
    findings = []
    for code in codes:
        found = best.get(code) or {"status": "unclear", "rationale": "AI không trả kết quả cho ý này; cần người kiểm tra.", "quotes": []}
        findings.append({"code": code, **found})
    return {"model": settings.MODEL, "promptVersion": PROMPT_VERSION, "findings": findings, "dropped": dropped}
