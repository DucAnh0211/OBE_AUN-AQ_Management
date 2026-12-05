"""AI Evidence Assistant for one requirement: evidence already in the store that may support it but is not linked yet
("matches"), and documents it still lacks ("suggestions"). Advisory only; nothing is stored."""
from typing import Literal

from pydantic import BaseModel, ConfigDict, Field

from .. import llm, settings
from ..prompts.suggestions import PROMPT_VERSION, SYSTEM

MAX_SUGGESTIONS = 6
MAX_MATCHES = 5


class StrictModel(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)


class EvidenceInput(StrictModel):
    title: str = Field(min_length=1, max_length=300)
    kind: Literal["document", "lms_data", "sar_excerpt"]


class CandidateInput(StrictModel):
    id: int = Field(ge=1)
    title: str = Field(min_length=1, max_length=300)
    kind: Literal["document", "lms_data", "sar_excerpt"]
    docType: str | None = Field(default=None, max_length=40)
    summary: str | None = Field(default=None, max_length=800)


class SuggestionRequest(StrictModel):
    requirementCode: str = Field(pattern=r"^\d{1,2}\.\d{1,2}$")
    statement: str = Field(min_length=1, max_length=2000)
    criterionCode: str = Field(pattern=r"^\d{1,2}$")
    criterionTitle: str = Field(max_length=300)
    status: Literal["covered", "sar_only", "data_only", "empty"]
    expectations: list[str] = Field(max_length=40)
    claims: list[str] = Field(max_length=60)
    evidence: list[EvidenceInput] = Field(max_length=200)
    checkpoints: list[str] = Field(default_factory=list, max_length=12)
    candidates: list[CandidateInput] = Field(default_factory=list, max_length=40)


class LlmSuggestion(StrictModel):
    title: str
    reason: str
    kind: Literal["document", "lms_data"]
    expectation: str | None


class LlmMatch(StrictModel):
    candidateId: int
    reason: str


class LlmSuggestions(StrictModel):
    matches: list[LlmMatch]
    suggestions: list[LlmSuggestion]


def _key(value: str) -> str:
    return " ".join(value.split()).casefold()


def suggest(request: SuggestionRequest) -> dict:
    payload = request.model_dump()
    payload["claims"] = [c[:600] for c in request.claims]
    result = llm.structured(settings.MODEL, LlmSuggestions, SYSTEM, payload, timeout=60)
    candidates = {c.id: c for c in request.candidates}
    matches, chosen = [], set()
    for m in result.matches:
        reason = " ".join(m.reason.split())
        # Only an id that was offered; the model cannot point at evidence it was not shown.
        if m.candidateId not in candidates or m.candidateId in chosen or not 3 <= len(reason) <= 500:
            continue
        chosen.add(m.candidateId)
        matches.append({"evidenceId": m.candidateId, "title": candidates[m.candidateId].title, "reason": reason})
        if len(matches) >= MAX_MATCHES:
            break
    expectations = {_key(e): e for e in request.expectations}
    existing = {_key(e.title) for e in request.evidence} | {_key(c.title) for c in request.candidates}
    suggestions, seen = [], set()
    for s in result.suggestions:
        title, reason = " ".join(s.title.split()), " ".join(s.reason.split())
        if not 3 <= len(title) <= 300 or not 3 <= len(reason) <= 1000 or _key(title) in existing or _key(title) in seen:
            continue
        seen.add(_key(title))
        # An expectation the model names must be one of the guide's own entries, copied back exactly.
        expectation = expectations.get(_key(s.expectation)) if s.expectation else None
        suggestions.append({"title": title, "reason": reason, "kind": s.kind, "expectation": expectation})
        if len(suggestions) >= MAX_SUGGESTIONS:
            break
    return {"model": settings.MODEL, "promptVersion": PROMPT_VERSION, "matches": matches, "suggestions": suggestions}
