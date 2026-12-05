"""Chunking of a general document (and of an evidence document) for the knowledge base.

Taken over from SV5 (modules/sv5/knowledge/ai/chunking.py) with the same algorithm and PIPELINE_VERSION, so chunks indexed
before the move and after it are interchangeable. A SAR is not chunked here: .NET builds its chunks from the sections and
blocks a person confirmed (see KnowledgeChunking.ForSar) and sends them to /index/texts for embedding only.
"""
from modules.sv5.knowledge.ai.errors import PipelineError

SIZE = 1200
OVERLAP = 150
PIPELINE_VERSION = "python-ocr-v1/1200-150"
MAX_CHUNKS = 2000


def chunk(sections: list[dict]) -> list[dict]:
    # <= 4800 UTF-8 bytes/chunk, below the embedding token limit even for non-Latin text.
    result: list[dict] = []
    for section in sections:
        text = section["text"]
        start = 0
        while start < len(text):
            end = min(start + SIZE, len(text))
            if end < len(text):
                space = text.rfind(" ", start, end)
                if space > start + SIZE // 2:
                    end = space
            piece = text[start:end]
            if piece.strip():
                result.append({"ordinal": len(result) + 1, "text": piece, "locator": section["locator"], "startOffset": start})
            if len(result) > MAX_CHUNKS:
                raise PipelineError("Tài liệu vượt 2.000 chunks. Hãy chia nhỏ tài liệu.")
            if end == len(text):
                break
            start = max(start + 1, end - OVERLAP)
    if not result:
        raise PipelineError("Không có văn bản để tạo embedding.")
    return result
