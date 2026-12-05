"""AI Evidence Assistant for one document: summary, document type and the requirements it may support.

Advisory: .NET stores the result apart from what a person wrote, and every suggested requirement link starts unconfirmed.
Text extraction is SV5's (PDF, DOCX, TXT, MD; OCR for scanned pages); images carry no text and are not sent here.
"""
from typing import Literal

from pydantic import BaseModel, ConfigDict, Field

from modules.sv5.knowledge.ai.extraction import extract as extract_text

from .. import llm, settings
from ..errors import SarError
from ..prompts.evidence import DOC_TYPES, PROMPT_VERSION, SYSTEM
from .claims import _norm, plain
from .rubric import grounded

MAX_TEXT = 30_000
MAX_REQUIREMENTS = 5
DocType = Literal["decision_regulation", "programme_spec", "syllabus", "meeting_minutes", "survey_feedback", "report",
                  "exam_rubric", "plan", "statistics", "other"]


class StrictModel(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)


class RequirementOption(StrictModel):
    code: str = Field(pattern=r"^\d{1,2}\.\d{1,2}$")
    statement: str = Field(min_length=1, max_length=2000)


class EvidenceAnalysisRequest(StrictModel):
    title: str = Field(min_length=1, max_length=300)
    requirements: list[RequirementOption] = Field(min_length=1, max_length=80)


class LlmRequirementMatch(StrictModel):
    code: str
    reason: str
    quote: str


class LlmEvidenceAnalysis(StrictModel):
    summary: str
    docType: DocType
    requirements: list[LlmRequirementMatch]


def read_text(file_name: str, content: bytes, deadline: float) -> tuple[str, str | None]:
    sections, warning = extract_text(file_name, content, deadline)
    return "\n\n".join(s["text"].strip() for s in sections if s["text"].strip()), warning


def analyze(text: str, request: EvidenceAnalysisRequest) -> dict:
    if sum(ch.isalnum() for ch in text) < 40:
        raise SarError("Tài liệu gần như không có chữ đọc được; AI không phân tích được.")
    sample = plain(text[:MAX_TEXT])
    result = llm.structured(settings.MODEL, LlmEvidenceAnalysis, SYSTEM, {
        "title": request.title, "docTypes": DOC_TYPES, "requirements": [r.model_dump() for r in request.requirements],
        "text": sample}, timeout=90)
    summary = _norm(result.summary)
    if len(summary) < 10:
        raise SarError("AI chưa tóm tắt được tài liệu. Hãy thử lại.")
    allowed = {r.code for r in request.requirements}
    matches, seen, dropped = [], set(), 0
    for m in result.requirements:
        if m.code not in allowed or m.code in seen:
            continue
        reason = _norm(m.reason)
        quotes, bad = grounded([m.quote], sample)
        dropped += bad  # the hallucination count of the evaluation: quotes that are not in the document
        if not quotes or not 3 <= len(reason) <= 500:
            continue
        seen.add(m.code)
        matches.append({"code": m.code, "reason": reason, "quote": quotes[0][:600]})
        if len(matches) >= MAX_REQUIREMENTS:
            break
    return {"model": settings.MODEL, "promptVersion": PROMPT_VERSION, "summary": summary[:800], "docType": result.docType,
            "requirements": matches, "truncated": len(text) > MAX_TEXT, "characters": len(text), "dropped": dropped}
