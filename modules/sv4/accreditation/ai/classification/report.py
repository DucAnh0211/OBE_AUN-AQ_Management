"""AI self-assessment report: a draft of one AUN-QA criterion (situation, strengths, weaknesses, improvements, rating).

Every statement may cite only the sources offered in the request ("E…" evidence of the dossier, "D…" figures the system computed).
A reference the model invents is dropped and counted; a situation or strength left without any reference stays in the draft
but is marked unsupported, so a person sees it needs evidence. A draft without any supported statement is never rated above 3.
"""
import re
from typing import Literal

from pydantic import BaseModel, ConfigDict, Field

from .. import llm, settings
from ..errors import SarError, TruncatedError
from ..prompts.report import PROMPT_VERSION, SYSTEM

MAX_ITEMS = 8
MAX_MISSING = 10
MAX_TEXT = 1200
# Reasoning models count their thinking in the completion budget: a criterion needs far more room than one rubric window.
MAX_COMPLETION_TOKENS = 16000
PARTS = ("situation", "strengths", "weaknesses", "improvements")
# Parts that state facts about the programme: they need a source.
GROUNDED = ("situation", "strengths")


class StrictModel(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)


class RequirementInput(StrictModel):
    code: str = Field(pattern=r"^\d{1,2}\.\d{1,2}$")
    statement: str = Field(min_length=1, max_length=2000)
    status: Literal["covered", "sar_only", "data_only", "empty"]
    checkpoints: list[str] = Field(default_factory=list, max_length=12)


class SourceInput(StrictModel):
    ref: str = Field(pattern=r"^[ED]\d{1,9}$")
    title: str = Field(min_length=1, max_length=300)
    kind: Literal["document", "lms_data", "fact"]
    detail: str | None = Field(default=None, max_length=2000)
    requirements: list[str] = Field(default_factory=list, max_length=40)


class ReportRequest(StrictModel):
    programName: str = Field(min_length=1, max_length=300)
    frameworkVersion: str = Field(max_length=60)
    criterionCode: str = Field(pattern=r"^\d{1,2}$")
    criterionTitle: str = Field(min_length=1, max_length=300)
    requirements: list[RequirementInput] = Field(min_length=1, max_length=20)
    sources: list[SourceInput] = Field(default_factory=list, max_length=90)
    sarClaims: list[str] = Field(default_factory=list, max_length=40)


class LlmStatement(StrictModel):
    text: str
    refs: list[str]


class LlmSection(StrictModel):
    situation: list[LlmStatement]
    strengths: list[LlmStatement]
    weaknesses: list[LlmStatement]
    improvements: list[LlmStatement]
    missingEvidence: list[str]
    rating: int
    ratingRationale: str


def _norm(text: str) -> str:
    return re.sub(r"\s+", " ", text or "").strip()


def _clean(items: list[LlmStatement], offered: set[str]) -> tuple[list[dict], int]:
    """Statements with only offered references, in order; how many references were dropped."""
    kept, dropped = [], 0
    for item in items:
        text = _norm(re.sub(r"\[(?:[ED]\d+(?:\s*,\s*)?)+\]", "", item.text))[:MAX_TEXT]
        if not text:
            continue
        refs = []
        for ref in item.refs:
            ref = ref.strip().upper()
            if ref in offered:
                if ref not in refs:
                    refs.append(ref)
            else:
                dropped += 1
        kept.append({"text": text, "refs": refs})
        if len(kept) == MAX_ITEMS:
            break
    return kept, dropped


def write(request: ReportRequest) -> dict:
    refs = [s.ref for s in request.sources]
    if len(set(refs)) != len(refs):
        raise SarError("Mã nguồn trong yêu cầu báo cáo bị trùng.")
    codes = [r.code for r in request.requirements]
    if any(not c.startswith(request.criterionCode + ".") for c in codes):
        raise SarError("Tiêu chí không thuộc tiêu chuẩn được soạn.")
    try:
        answer = llm.structured(settings.MODEL, LlmSection, SYSTEM, request.model_dump(), timeout=240,
                                max_tokens=MAX_COMPLETION_TOKENS)
    except TruncatedError:
        raise SarError("AI chưa viết xong tiêu chuẩn này (vượt giới hạn độ dài). Hãy thử lại.") from None
    offered = set(refs)
    result, dropped = {}, 0
    for part in PARTS:
        result[part], bad = _clean(getattr(answer, part), offered)
        dropped += bad
    supported = sum(1 for part in GROUNDED for s in result[part] if s["refs"])
    rating = min(max(int(answer.rating), 1), 7)
    rationale = _norm(answer.ratingRationale)[:800]
    if supported == 0 and rating > 3:
        rating = 3
        rationale = (rationale + " Hệ thống hạ mức gợi ý xuống 3 vì bản nháp chưa có nhận định nào dẫn được minh chứng.").strip()
    missing = []
    for text in answer.missingEvidence:
        text = _norm(text)[:300]
        if text and text not in missing:
            missing.append(text)
    return {"model": settings.MODEL, "promptVersion": PROMPT_VERSION, **result, "missingEvidence": missing[:MAX_MISSING],
            "rating": rating, "ratingRationale": rationale, "dropped": dropped}
