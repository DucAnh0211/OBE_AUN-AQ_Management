"""Embeddings for the knowledge base index, OpenAI-compatible /embeddings (taken over from SV5, now on LLM_BASE_URL)."""
import math
import time

import httpx

from modules.sv5.knowledge.ai.errors import PipelineError
from modules.sv5.knowledge.ai.extraction import check_deadline

from .. import llm, settings

BATCH = 32


def embed(chunks: list[dict], model: str, deadline: float) -> int:
    """Adds "embedding" to every chunk in place; returns the dimension. All vectors must have the same dimension."""
    if not settings.API_KEY:
        raise PipelineError("Chưa cấu hình LLM_API_KEY trên Python service.")
    dimension = None
    with httpx.Client() as client:
        for offset in range(0, len(chunks), BATCH):
            check_deadline(deadline)
            batch = chunks[offset:offset + BATCH]
            try:
                response = client.post(f"{settings.LLM_BASE_URL}/embeddings",
                    headers={"Authorization": f"Bearer {settings.API_KEY}"},
                    json={"model": model, "input": [c["text"] for c in batch], "encoding_format": "float"},
                    timeout=max(1, min(90, deadline - time.monotonic())))
                if response.status_code != 200:
                    raise PipelineError(f"Dịch vụ embedding trả HTTP {response.status_code}. Kiểm tra API key, quyền model hoặc hạn mức rồi thử lại.")
                body = response.json()
                llm.count(body)
                rows = sorted(body["data"], key=lambda row: row["index"])
                if len(rows) != len(batch) or [row["index"] for row in rows] != list(range(len(batch))):
                    raise PipelineError("Số lượng/thứ tự embedding không khớp đầu vào.")
                for item, row in zip(batch, rows):
                    vector = row["embedding"]
                    if dimension is None:
                        dimension = len(vector)
                    if not 0 < len(vector) <= 4096 or len(vector) != dimension or not all(isinstance(v, (int, float)) and math.isfinite(v) for v in vector):
                        raise PipelineError("Embedding trả về không hợp lệ.")
                    item["embedding"] = vector
            except PipelineError:
                raise
            except Exception as error:
                raise PipelineError("Không kết nối được dịch vụ embedding hoặc phản hồi không hợp lệ. Hãy thử lại.") from error
    return dimension or 0
