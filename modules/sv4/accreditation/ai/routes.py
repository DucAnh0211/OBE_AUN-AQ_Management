"""Internal SV4 endpoints called by the .NET Accreditation module only (X-Service-Key)."""
import hmac
import json
import threading
import time
from typing import Annotated

from fastapi import APIRouter, Depends, File, Form, Header, HTTPException, UploadFile
from pydantic import BaseModel, ConfigDict, Field, ValidationError

from modules.sv5.knowledge.ai.errors import PipelineError
from modules.sv5.knowledge.ai.extraction import extract as extract_text

from . import llm, settings
from .classification import evidence as evidence_ai
from .classification.claims import ClaimsRequest, extract as extract_claims
from .classification.report import ReportRequest, write as write_report
from .classification.rubric import RubricRequest, check as check_rubric
from .classification.suggestions import SuggestionRequest, suggest
from .errors import SarError
from .ingestion import cut as cut_sar
from .ingestion import layout, outline
from .prompts.claims import PROMPT_VERSION
from .prompts.evidence import PROMPT_VERSION as EVIDENCE_PROMPT_VERSION
from .prompts.report import PROMPT_VERSION as REPORT_PROMPT_VERSION
from .prompts.rubric import PROMPT_VERSION as RUBRIC_PROMPT_VERSION
from .prompts.suggestions import PROMPT_VERSION as SUGGESTIONS_PROMPT_VERSION

from .indexing import chunking as kb_chunking
from .indexing import embeddings as kb_embeddings

MAX_BYTES = 20 * 1024 * 1024
sectioning = threading.BoundedSemaphore(1)
# Evidence documents are read apart from SARs, two at a time.
reading = threading.BoundedSemaphore(2)
# Knowledge base index: one document at a time, like the SV5 pipeline it replaces.
indexing = threading.BoundedSemaphore(1)
SAR_PIPELINE_VERSION = "sv4-sar-structure/1"


def authorize(x_service_key: Annotated[str | None, Header()] = None) -> None:
    if len(settings.SERVICE_KEY) < 32:
        raise HTTPException(503, "Python service chưa cấu hình AI_SERVICE_KEY (ít nhất 32 ký tự).")
    if not x_service_key or not hmac.compare_digest(x_service_key, settings.SERVICE_KEY):
        raise HTTPException(401, "Service key không hợp lệ.")


router = APIRouter(prefix="/internal/accreditation", dependencies=[Depends(authorize)])


@router.get("/configuration")
def configuration() -> dict:
    return {"claimsConfigured": bool(settings.API_KEY), "model": settings.MODEL, "promptVersion": PROMPT_VERSION,
            "rubricPromptVersion": RUBRIC_PROMPT_VERSION, "evidencePromptVersion": EVIDENCE_PROMPT_VERSION,
            "suggestionsPromptVersion": SUGGESTIONS_PROMPT_VERSION, "reportPromptVersion": REPORT_PROMPT_VERSION,
            "embeddingConfigured": bool(settings.API_KEY), "embeddingModel": settings.EMBEDDING_MODEL,
            "error": None if settings.API_KEY else "Chưa cấu hình LLM_API_KEY trên Python service; SAR chỉ được cắt theo tiêu chí."}


def _framework(raw: str) -> list[dict]:
    try:
        parsed = json.loads(raw)
        framework = [{"code": str(c["code"]), "title": str(c.get("title") or ""), "titleEn": str(c.get("titleEn") or ""),
                      "requirements": [{"code": str(r["code"]), "statement": str(r.get("statement") or ""),
                                        "statementEn": str(r.get("statementEn") or "")} for r in c["requirements"]]} for c in parsed]
        if not 0 < len(framework) <= 20 or any(len(c["requirements"]) > 30 for c in framework):
            raise ValueError
        return framework
    except (ValueError, TypeError, KeyError):
        raise HTTPException(400, "Danh sách tiêu chí không hợp lệ.") from None


def _nodes(raw: str) -> list[dict]:
    try:
        parsed = json.loads(raw)
        nodes = [{"ordinal": int(n["ordinal"]), "kind": str(n["kind"]), "criterionCode": n.get("criterionCode"),
                  "requirementCode": n.get("requirementCode"), "title": str(n.get("title") or "")[:400],
                  "page": int(n.get("page") or 0), "top": None if n.get("top") is None else float(n["top"])} for n in parsed]
        if not 0 < len(nodes) <= outline.MAX_NODES or any(n["kind"] not in cut_sar.KINDS for n in nodes):
            raise ValueError
        return nodes
    except (ValueError, TypeError, KeyError):
        raise HTTPException(400, "Mục lục đã ghép không hợp lệ.") from None


def _read(file: UploadFile) -> bytes:
    content = file.file.read(MAX_BYTES + 1)
    if not 0 < len(content) <= MAX_BYTES:
        raise HTTPException(413, "File phải có dữ liệu và tối đa 20 MB.")
    return content


@router.post("/sar/outline")
def sar_outline(file: Annotated[UploadFile, File()], framework: Annotated[str, Form()]) -> dict:
    """Step 1–2: the SAR's own outline (bookmarks / heading styles / numbering) and a suggested AUN-QA place per node."""
    criteria = _framework(framework)
    if not sectioning.acquire(blocking=False):
        raise HTTPException(503, "Python đang xử lý một SAR khác. Hãy thử lại sau.")
    try:
        content = _read(file)
        nodes, source, warning = outline.read(file.filename or "", content, criteria, time.monotonic() + 540)
        return {"source": source, "nodes": nodes, "warning": warning}
    except PipelineError as error:
        raise HTTPException(422, str(error)) from None
    finally:
        file.file.close()
        sectioning.release()


@router.post("/sar/cut")
def sar_cut(file: Annotated[UploadFile, File()], nodes: Annotated[str, Form()], framework: Annotated[str, Form()]) -> dict:
    """Step 4: content cut at the confirmed outline, as text paragraphs, tables (cells) and images (pictures)."""
    confirmed, criteria = _nodes(nodes), _framework(framework)
    if not sectioning.acquire(blocking=False):
        raise HTTPException(503, "Python đang xử lý một SAR khác. Hãy thử lại sau.")
    try:
        content = _read(file)
        blocks = layout.read(file.filename or "", content, time.monotonic() + 540)
        sections, warning = cut_sar.cut(blocks, confirmed, {r["code"] for c in criteria for r in c["requirements"]})
        return {"sections": sections, "warning": warning}
    except PipelineError as error:
        raise HTTPException(422, str(error)) from None
    finally:
        file.file.close()
        sectioning.release()


def _llm_route(body: dict, schema, invalid: str, work) -> dict:
    """An LLM-backed route: 503 without a key, 400 on a malformed request, 502 on a failed call; tokens reported as "usage"."""
    if not settings.API_KEY:
        raise HTTPException(503, "Chưa cấu hình LLM_API_KEY trên Python service.")
    try:
        request = schema.model_validate(body)
    except ValidationError:
        raise HTTPException(400, invalid) from None
    with llm.tracking() as usage:
        try:
            result = work(request)
        except SarError as error:
            raise HTTPException(502, str(error)) from None
    return {**result, "usage": dict(usage)}


@router.post("/suggestions")
def suggestions(body: dict) -> dict:
    return _llm_route(body, SuggestionRequest, "Yêu cầu gợi ý minh chứng không hợp lệ.", suggest)


@router.post("/sar/claims")
def claims(body: dict) -> dict:
    return _llm_route(body, ClaimsRequest, "Yêu cầu tách claim không hợp lệ.", extract_claims)


@router.post("/sar/rubric")
def rubric(body: dict) -> dict:
    """SAR check of one requirement against its checkpoints, every positive verdict backed by a verbatim quote."""
    return _llm_route(body, RubricRequest, "Yêu cầu chấm SAR theo rubric không hợp lệ.", check_rubric)


@router.post("/report/criterion")
def report_criterion(body: dict) -> dict:
    """Draft of one AUN-QA criterion of the self-assessment report, every factual statement tied to an offered source."""
    return _llm_route(body, ReportRequest, "Yêu cầu soạn báo cáo tự đánh giá không hợp lệ.", write_report)


@router.post("/evidence/analyze")
def analyze_evidence(file: Annotated[UploadFile, File()], request: Annotated[str, Form()]) -> dict:
    """Summary, document type and fitting requirements of one evidence document (multipart: the file plus JSON "request")."""
    if not settings.API_KEY:
        raise HTTPException(503, "Chưa cấu hình LLM_API_KEY trên Python service.")
    try:
        parsed = evidence_ai.EvidenceAnalysisRequest.model_validate_json(request)
    except ValidationError:
        raise HTTPException(400, "Yêu cầu phân tích minh chứng không hợp lệ.") from None
    if not reading.acquire(blocking=False):
        raise HTTPException(503, "Python đang đọc các minh chứng khác. Hãy thử lại sau.")
    try:
        content = _read(file)
        text, warning = evidence_ai.read_text(file.filename or "", content, time.monotonic() + 240)
        with llm.tracking() as usage:
            result = evidence_ai.analyze(text, parsed)
        return {**result, "warning": warning, "usage": dict(usage)}
    except PipelineError as error:
        raise HTTPException(422, str(error)) from None
    except SarError as error:
        raise HTTPException(502, str(error)) from None
    finally:
        file.file.close()
        reading.release()


# --- Knowledge base index (SV4 ingestion; SV5 searches it and answers)

class IndexText(BaseModel):
    model_config = ConfigDict(extra="forbid")
    ordinal: int = Field(ge=1, le=kb_chunking.MAX_CHUNKS)
    text: str = Field(min_length=1, max_length=2400)
    locator: str = Field(max_length=100)
    startOffset: int = Field(ge=0)
    # .NET sends the same record it reads back; an embedding given here is ignored and recomputed.
    embedding: list[float] | None = None


class IndexTextsRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")
    model: str = Field(min_length=1, max_length=100)
    chunks: list[IndexText] = Field(min_length=1, max_length=kb_chunking.MAX_CHUNKS)


def _index_model(model: str) -> None:
    if model != settings.EMBEDDING_MODEL:
        raise HTTPException(409, "Model embedding đã thay đổi. Hãy thử lại để dùng cấu hình mới.")
    if not settings.API_KEY:
        raise HTTPException(503, "Chưa cấu hình LLM_API_KEY trên Python service.")
    if not indexing.acquire(blocking=False):
        raise HTTPException(503, "Python đang index một tài liệu khác. Hãy thử lại sau.")


@router.post("/index/document")
def index_document(file: Annotated[UploadFile, File()], model: Annotated[str, Form()], force_ocr: Annotated[bool, Form()] = False) -> dict:
    """A general or evidence document: text (OCR for scanned pages), chunks of 1,200 characters, embeddings."""
    _index_model(model)
    try:
        content = _read(file)
        deadline = time.monotonic() + 540
        sections, warning = extract_text(file.filename or "", content, deadline, force_ocr)
        chunks = kb_chunking.chunk(sections)
        with llm.tracking() as usage:
            kb_embeddings.embed(chunks, model, deadline)
        return {"model": model, "pipelineVersion": kb_chunking.PIPELINE_VERSION, "chunks": chunks, "warning": warning, "usage": dict(usage)}
    except PipelineError as error:
        raise HTTPException(422, str(error)) from None
    finally:
        file.file.close()
        indexing.release()


@router.post("/index/texts")
def index_texts(body: dict) -> dict:
    """Chunks .NET already cut (a SAR, by the sections a person confirmed): embeddings only."""
    try:
        request = IndexTextsRequest.model_validate(body)
    except ValidationError:
        raise HTTPException(400, "Yêu cầu index không hợp lệ.") from None
    if [c.ordinal for c in request.chunks] != list(range(1, len(request.chunks) + 1)):
        raise HTTPException(400, "Thứ tự chunk không hợp lệ.")
    _index_model(request.model)
    try:
        chunks = [c.model_dump() for c in request.chunks]
        with llm.tracking() as usage:
            kb_embeddings.embed(chunks, request.model, time.monotonic() + 540)
        return {"model": request.model, "pipelineVersion": SAR_PIPELINE_VERSION, "chunks": chunks, "warning": None, "usage": dict(usage)}
    except PipelineError as error:
        raise HTTPException(422, str(error)) from None
    finally:
        indexing.release()
