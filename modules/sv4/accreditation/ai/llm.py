"""Structured JSON calls to an OpenAI-compatible chat endpoint, with token usage counted per request."""
import json
from contextlib import contextmanager
from contextvars import ContextVar

import httpx
from pydantic import BaseModel

from . import settings
from .errors import SarError, TruncatedError

# Token counts of the LLM calls made while one route runs (one route may call the model per window of a long section).
_usage: ContextVar[dict | None] = ContextVar("sv4_llm_usage", default=None)


@contextmanager
def tracking():
    """Collects {inputTokens, outputTokens, calls} of every structured() call inside the block, failed calls included."""
    usage = {"inputTokens": 0, "outputTokens": 0, "calls": 0}
    token = _usage.set(usage)
    try:
        yield usage
    finally:
        _usage.reset(token)


def count(body: dict) -> None:
    """Adds the provider-reported tokens of one call to the tracking block, if any (chat and embedding calls alike)."""
    usage = _usage.get()
    if usage is None:
        return
    reported = body.get("usage") if isinstance(body, dict) else None
    reported = reported if isinstance(reported, dict) else {}
    usage["calls"] += 1
    for field, key in (("prompt_tokens", "inputTokens"), ("completion_tokens", "outputTokens")):
        value = reported.get(field)
        if isinstance(value, int) and 0 <= value < 10_000_000:
            usage[key] += value


def structured(model: str, schema: type[BaseModel], system: str, payload: dict, timeout: float = 90, max_tokens: int = 4000) -> BaseModel:
    if not settings.API_KEY:
        raise SarError("Chưa cấu hình LLM_API_KEY cho bước tách claim từ SAR.")
    try:
        with httpx.Client(timeout=timeout) as client:
            response = client.post(f"{settings.LLM_BASE_URL}/chat/completions",
                headers={"Authorization": f"Bearer {settings.API_KEY}"},
                json={"model": model, "store": False, "temperature": 0,
                      "messages": [{"role": "system", "content": system},
                                   {"role": "user", "content": json.dumps(payload, ensure_ascii=False)}],
                      "max_completion_tokens": max_tokens,
                      "response_format": {"type": "json_schema", "json_schema": {
                          "name": schema.__name__, "strict": True, "schema": schema.model_json_schema()}}})
        if response.status_code != 200:
            raise SarError(f"Dịch vụ LLM trả HTTP {response.status_code}. Kiểm tra model, API key và hạn mức.")
        body = response.json()
        count(body)
        choice = body["choices"][0]
        if choice["finish_reason"] == "length":
            raise TruncatedError("LLM chưa trả đủ kết quả cho một đoạn SAR. Hãy thử lại.")
        if choice["finish_reason"] != "stop" or choice["message"].get("refusal"):
            raise SarError("LLM chưa trả đủ kết quả cho một đoạn SAR. Hãy thử lại.")
        return schema.model_validate_json(choice["message"]["content"])
    except SarError:
        raise
    except Exception as error:
        raise SarError("Phản hồi LLM không hợp lệ hoặc chưa kết nối được dịch vụ LLM.") from error
