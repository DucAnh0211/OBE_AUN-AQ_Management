"""Deterministic OpenAI-compatible /v1/chat/completions stand-in for the SV4 AI smoke test. No network, no paid calls.

Claims: every non-empty line of the section text that mentions a known keyword becomes one claim quoting that line verbatim,
plus one invented claim (quote not in the text). Rubric: the first checkpoint is addressed by the first line (plus an invented
quote), the last one is "addressed" by an invented quote only (so it must come back "unclear"), the rest are missing.
Evidence analysis: a summary, a type, one grounded and one invented requirement match. Suggestions: the first candidate and
an id that was never offered. Every answer reports token usage like a real provider.
"""
import json
import re
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

KEY = "fake-llm-key"
TOPICS = {"ma trận": "clo_plo_matrix", "plo": "plo_catalog", "đánh giá": "assessment_scheme", "rubric": "assessment_scheme"}
CODE = re.compile(r"\[(H[\d.]+)\]")
INVENTED = "Trường đạt giải thưởng chất lượng quốc tế năm 2025."


def claims(payload: dict) -> list[dict]:
    allowed = [r["code"] for r in payload["requirements"]]
    target = payload.get("requirementCode") or allowed[0]
    result = []
    for line in payload["text"].split("\n"):
        line = line.strip()
        lower = line.lower()
        topics = sorted({t for k, t in TOPICS.items() if k in lower})
        if not line or not (topics or CODE.search(line)):
            continue
        result.append({"text": CODE.sub("", line).strip(" ."), "quote": line, "requirementCodes": [target],
                       "citedCodes": CODE.findall(line), "lmsTopics": topics})
    result.append({"text": "Trường đạt giải thưởng chất lượng quốc tế", "quote": INVENTED,
                   "requirementCodes": [target], "citedCodes": ["H9.99.99.99"], "lmsTopics": []})
    return result


def first_line(text: str) -> str:
    return next(line.strip() for line in text.split("\n") if line.strip() and not line.startswith(("⟦", "|")))


def rubric(payload: dict) -> list[dict]:
    codes = [c["code"] for c in payload["checkpoints"]]
    result = []
    for i, code in enumerate(codes):
        if i == 0:
            result.append({"code": code, "status": "addressed", "rationale": "SAR mô tả cụ thể.", "quotes": [first_line(payload["text"]), INVENTED]})
        elif i == len(codes) - 1:
            result.append({"code": code, "status": "addressed", "rationale": "SAR khẳng định đã làm.", "quotes": [INVENTED]})
        else:
            result.append({"code": code, "status": "missing", "rationale": "SAR không nói tới ý này.", "quotes": []})
    return result


def evidence(payload: dict) -> dict:
    codes = [r["code"] for r in payload["requirements"]]
    return {"summary": f"Tài liệu “{payload['title']}” của nhà trường.",
            "docType": "decision_regulation" if "quy" in payload["text"].lower() else "other",
            "requirements": [{"code": "4.2" if "4.2" in codes else codes[0], "reason": "Tài liệu nêu quy định đánh giá.", "quote": first_line(payload["text"])},
                             {"code": codes[-1], "reason": "Không có căn cứ.", "quote": INVENTED}]}


def suggestions(payload: dict) -> dict:
    """Two useful proposals, one duplicate of existing evidence and one invented guide entry (both must be filtered/cleared);
    a match with the first offered candidate and one with an id that was never offered."""
    first = payload["expectations"][0] if payload["expectations"] else None
    existing = payload["evidence"][0]["title"] if payload["evidence"] else "Không trùng"
    candidates = payload.get("candidates") or []
    return {"matches": ([{"candidateId": candidates[0]["id"], "reason": "Có thể chứng minh yêu cầu."}] if candidates else [])
            + [{"candidateId": 999999, "reason": "Không có trong kho."}],
            "suggestions": [
        {"title": f"Biên bản rà soát cho yêu cầu {payload['requirementCode']}", "reason": "Chứng minh yêu cầu được thực hiện.",
         "kind": "document", "expectation": first},
        {"title": existing, "reason": "Trùng minh chứng đã có.", "kind": "document", "expectation": None},
        {"title": "Báo cáo khảo sát các bên liên quan", "reason": "Bổ sung ý kiến bên liên quan.", "kind": "document",
         "expectation": "Danh mục không có trong Guide"},
    ]}


def answer(payload: dict) -> dict:
    if "expectations" in payload:
        return suggestions(payload)
    if "docTypes" in payload:
        return evidence(payload)
    if "checkpoints" in payload:
        return {"findings": rubric(payload)}
    return {"claims": claims(payload)}


def embeddings(body: dict) -> dict:
    """Deterministic 8-dimensional vectors from the text (knowledge base index)."""
    import hashlib
    rows = [{"index": i, "embedding": [b / 255 for b in hashlib.sha256(text.encode()).digest()[:8]]} for i, text in enumerate(body["input"])]
    return {"object": "list", "model": body["model"], "data": rows, "usage": {"prompt_tokens": sum(len(t) // 4 for t in body["input"])}}


class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        if self.path not in ("/v1/chat/completions", "/v1/embeddings") or self.headers.get("Authorization") != f"Bearer {KEY}":
            self.send_response(401)
            self.end_headers()
            return
        raw = self.rfile.read(int(self.headers["Content-Length"]))
        body = json.loads(raw)
        if self.path == "/v1/embeddings":
            reply = json.dumps(embeddings(body)).encode()
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.end_headers()
            self.wfile.write(reply)
            return
        payload = json.loads(body["messages"][1]["content"])
        content = json.dumps(answer(payload), ensure_ascii=False)
        reply = json.dumps({"id": "fake", "object": "chat.completion", "model": body["model"],
                            "usage": {"prompt_tokens": len(raw) // 4, "completion_tokens": len(content) // 4},
                            "choices": [{"index": 0, "finish_reason": "stop", "message": {"role": "assistant", "content": content}}]})
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.end_headers()
        self.wfile.write(reply.encode())

    def log_message(self, *args):
        pass


if __name__ == "__main__":
    ThreadingHTTPServer(("0.0.0.0", 9100), Handler).serve_forever()
