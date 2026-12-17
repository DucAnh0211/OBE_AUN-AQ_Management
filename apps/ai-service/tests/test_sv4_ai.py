import app  # Initialize the repository module path for native test execution.
import json
import unittest
from unittest.mock import patch

from fastapi.testclient import TestClient

from app.main import app
from modules.sv4.accreditation.ai import llm, settings
from modules.sv4.accreditation.ai.classification import evidence as ev
from modules.sv4.accreditation.ai.classification import report as rp
from modules.sv4.accreditation.ai.classification import rubric as rb
from modules.sv4.accreditation.ai.classification import suggestions as sg
from modules.sv4.accreditation.ai.errors import SarError, TruncatedError

KEY = "k" * 40
SECTION = ("CTĐT công bố 10 PLO trên website khoa [H1.01.01.01]. PLO được xây dựng theo thang Bloom.\n"
           "Hằng năm khoa phổ biến chuẩn đầu ra cho sinh viên khóa mới trong tuần sinh hoạt công dân.\n"
           "⟦Bảng 1⟧\n| PLO | Bloom |\n| PLO1 | Áp dụng |")
CHECKPOINTS = [
    {"code": "1.1.a", "text": "ELO được xây dựng theo một thang đo tư duy", "questions": ["How are the expected learning outcomes formulated?"]},
    {"code": "1.1.b", "text": "ELO tương thích với tầm nhìn, sứ mạng", "questions": []},
    {"code": "1.1.c", "text": "ELO được phổ biến tới các bên liên quan", "questions": []},
]


def rubric_request(text=SECTION, checkpoints=CHECKPOINTS):
    return rb.RubricRequest(requirementCode="1.1", statement="The ELOs are formulated...", heading="Tiêu chí 1.1", text=text,
                            checkpoints=[rb.CheckpointInput(**c) for c in checkpoints])


def finding(code, status, quotes, rationale="Căn cứ."):
    return rb.LlmFinding(code=code, status=status, quotes=quotes, rationale=rationale)


class RubricTests(unittest.TestCase):
    def test_verdicts_are_grounded_in_verbatim_quotes(self):
        answer = rb.LlmRubric(findings=[
            finding("1.1.a", "addressed", ["PLO được xây dựng theo thang Bloom.", "PLO được viết theo SOLO."]),
            finding("1.1.b", "addressed", ["CTĐT tương thích hoàn toàn với sứ mạng của trường."]),  # invented quote
            finding("1.1.c", "partial", ["hằng năm khoa phổ biến chuẩn đầu ra cho sinh viên khóa mới"]),
            finding("9.9.z", "addressed", ["PLO được xây dựng theo thang Bloom."]),  # not a checkpoint of the request
        ])
        with patch.object(rb.llm, "structured", return_value=answer) as call:
            result = rb.check(rubric_request())
        found = {f["code"]: f for f in result["findings"]}
        self.assertEqual(list(found), ["1.1.a", "1.1.b", "1.1.c"])
        self.assertEqual(found["1.1.a"]["status"], "addressed")
        self.assertEqual(found["1.1.a"]["quotes"], ["PLO được xây dựng theo thang Bloom."])
        self.assertEqual(found["1.1.b"]["status"], "unclear")  # a "yes" without a real quote needs a person
        self.assertEqual(found["1.1.b"]["quotes"], [])
        self.assertIn("nguyên văn", found["1.1.b"]["rationale"])
        self.assertEqual(found["1.1.c"]["status"], "partial")  # case and spacing aside, the quote is in the text
        self.assertEqual(result["dropped"], 2)
        self.assertEqual(result["promptVersion"], "sar-rubric/1")
        payload = call.call_args.args[3]
        self.assertEqual([c["code"] for c in payload["checkpoints"]], ["1.1.a", "1.1.b", "1.1.c"])
        self.assertIn("⟦Bảng 1⟧", payload["text"])

    def test_a_checkpoint_the_model_skips_is_unclear(self):
        answer = rb.LlmRubric(findings=[finding("1.1.a", "missing", ["PLO được xây dựng theo thang Bloom."])])
        with patch.object(rb.llm, "structured", return_value=answer):
            result = rb.check(rubric_request())
        found = {f["code"]: f for f in result["findings"]}
        self.assertEqual(found["1.1.a"], {"code": "1.1.a", "status": "missing", "rationale": "Căn cứ.", "quotes": []})
        self.assertEqual(found["1.1.b"]["status"], "unclear")
        self.assertEqual(found["1.1.c"]["status"], "unclear")

    def test_windows_keep_the_best_verdict_and_its_quotes(self):
        first = "Đoạn mở đầu nói về lịch sử khoa và đội ngũ giảng viên.\n" * 300
        second = "Chuẩn đầu ra được phổ biến trên website và trong sổ tay sinh viên."
        text = first + second
        seen = []

        def structured(model, schema, system, payload, **kw):
            seen.append(payload["text"])
            if second in payload["text"]:
                return rb.LlmRubric(findings=[finding("1.1.c", "addressed", [second]), finding("1.1.a", "partial", [])])
            return rb.LlmRubric(findings=[finding("1.1.c", "missing", []), finding("1.1.a", "missing", [])])

        with patch.object(rb.llm, "structured", side_effect=structured):
            result = rb.check(rubric_request(text=text, checkpoints=CHECKPOINTS[::2]))
        self.assertGreater(len(seen), 1)
        found = {f["code"]: f for f in result["findings"]}
        self.assertEqual(found["1.1.c"]["status"], "addressed")
        self.assertEqual(found["1.1.c"]["quotes"], [second])
        self.assertEqual(found["1.1.a"]["status"], "unclear")  # "partial" without a quote beats "missing" but needs a person

    def test_a_truncated_window_is_asked_in_halves(self):
        text = "\n".join(f"Đoạn {i}: chuẩn đầu ra được phổ biến cho khóa {i}." for i in range(40))
        calls = []

        def structured(model, schema, system, payload, **kw):
            calls.append(payload["text"])
            if len(calls) == 1:
                raise TruncatedError("cut short")
            line = payload["text"].split("\n")[0]
            return rb.LlmRubric(findings=[finding("1.1.c", "addressed", [line])])

        with patch.object(rb.llm, "structured", side_effect=structured):
            result = rb.check(rubric_request(text=text, checkpoints=CHECKPOINTS[2:]))
        self.assertEqual(len(calls), 3)
        self.assertEqual(len(result["findings"][0]["quotes"]), 2)  # both halves add their quote

    def test_checkpoints_must_belong_to_the_requirement(self):
        with self.assertRaises(SarError):
            rb.check(rubric_request(checkpoints=[{"code": "2.1.a", "text": "x"}]))


class UsageTests(unittest.TestCase):
    def test_tokens_are_counted_per_request(self):
        class Response:
            status_code = 200

            def json(self):
                return {"usage": {"prompt_tokens": 120, "completion_tokens": 30},
                        "choices": [{"finish_reason": "stop", "message": {"content": json.dumps({"findings": []})}}]}

        class Client:
            def __init__(self, *a, **kw): pass
            def __enter__(self): return self
            def __exit__(self, *a): return False
            def post(self, *a, **kw): return Response()

        with patch.object(settings, "API_KEY", "x"), patch.object(llm.httpx, "Client", Client):
            with llm.tracking() as usage:
                llm.structured("m", rb.LlmRubric, "s", {})
                llm.structured("m", rb.LlmRubric, "s", {})
            llm.structured("m", rb.LlmRubric, "s", {})  # outside any tracking block: not counted anywhere
        self.assertEqual(usage, {"inputTokens": 240, "outputTokens": 60, "calls": 2})


class EvidenceAnalysisTests(unittest.TestCase):
    text = ("QUYẾT ĐỊNH số 123/QĐ-ĐHXD về việc ban hành Quy chế đánh giá kết quả học tập của sinh viên năm 2024.\n"
            "Điều 5. Sinh viên được phúc khảo bài thi trong vòng 10 ngày kể từ ngày công bố điểm.")
    request = ev.EvidenceAnalysisRequest(title="Quy chế đánh giá 2024", requirements=[
        ev.RequirementOption(code="4.2", statement="Assessment and appeal policies are explicit"),
        ev.RequirementOption(code="4.3", statement="Progression standards are explicit")])

    def test_matches_need_a_known_code_and_a_real_quote(self):
        answer = ev.LlmEvidenceAnalysis(summary="Quyết định ban hành quy chế đánh giá kết quả học tập năm 2024.", docType="decision_regulation",
            requirements=[
                ev.LlmRequirementMatch(code="4.2", reason="Quy định phúc khảo rõ ràng.",
                                       quote="Sinh viên được phúc khảo bài thi trong vòng 10 ngày kể từ ngày công bố điểm."),
                ev.LlmRequirementMatch(code="4.2", reason="Trùng.", quote="Sinh viên được phúc khảo bài thi trong vòng 10 ngày"),
                ev.LlmRequirementMatch(code="4.3", reason="Không có căn cứ.", quote="Sinh viên được xét tốt nghiệp sau 4 năm."),
                ev.LlmRequirementMatch(code="8.1", reason="Mã lạ.", quote="Điều 5."),
            ])
        with patch.object(ev.llm, "structured", return_value=answer) as call:
            result = ev.analyze(self.text, self.request)
        self.assertEqual([m["code"] for m in result["requirements"]], ["4.2"])
        self.assertEqual(result["docType"], "decision_regulation")
        self.assertEqual(result["dropped"], 1)  # only the invented quote counts; a duplicate or foreign code is just skipped
        self.assertFalse(result["truncated"])
        self.assertIn("exam_rubric", call.call_args.args[3]["docTypes"])

    def test_long_documents_are_cut_and_empty_ones_refused(self):
        answer = ev.LlmEvidenceAnalysis(summary="Một tài liệu dài về quy chế.", docType="other", requirements=[])
        with patch.object(ev.llm, "structured", return_value=answer) as call:
            result = ev.analyze(self.text * 400, self.request)
        self.assertTrue(result["truncated"])
        self.assertEqual(len(call.call_args.args[3]["text"]), ev.MAX_TEXT)
        with self.assertRaises(SarError):
            ev.analyze("   ...  12 ", self.request)

    def test_doc_type_outside_the_vocabulary_is_rejected_by_the_schema(self):
        with self.assertRaises(Exception):
            ev.LlmEvidenceAnalysis.model_validate({"summary": "x" * 20, "docType": "invoice", "requirements": []})


class MatchTests(unittest.TestCase):
    def test_matches_must_be_offered_candidates(self):
        request = sg.SuggestionRequest(requirementCode="4.2", statement="Assessment policies are explicit", criterionCode="4",
                                       criterionTitle="Đánh giá người học", status="sar_only", expectations=["Examination regulations"],
                                       claims=[], evidence=[], checkpoints=["Quy định đánh giá rõ ràng"],
                                       candidates=[sg.CandidateInput(id=7, title="Quy chế đánh giá 2024", kind="document",
                                                                     docType="decision_regulation", summary="Quy chế đánh giá.")])
        answer = sg.LlmSuggestions(
            matches=[sg.LlmMatch(candidateId=7, reason="Quy chế nêu quy định phúc khảo."), sg.LlmMatch(candidateId=99, reason="Không có."),
                     sg.LlmMatch(candidateId=7, reason="Trùng.")],
            suggestions=[sg.LlmSuggestion(title="Quy chế đánh giá 2024", reason="Đã có trong kho.", kind="document", expectation=None),
                         sg.LlmSuggestion(title="Thông báo lịch phúc khảo", reason="Chứng minh phổ biến tới sinh viên.", kind="document",
                                          expectation="examination regulations")])
        with patch.object(sg.llm, "structured", return_value=answer):
            result = sg.suggest(request)
        self.assertEqual(result["matches"], [{"evidenceId": 7, "title": "Quy chế đánh giá 2024", "reason": "Quy chế nêu quy định phúc khảo."}])
        self.assertEqual([s["title"] for s in result["suggestions"]], ["Thông báo lịch phúc khảo"])
        self.assertEqual(result["suggestions"][0]["expectation"], "Examination regulations")


class RouteTests(unittest.TestCase):
    def setUp(self):
        self.client = TestClient(app)
        self.headers = {"X-Service-Key": KEY}

    def test_rubric_route_reports_usage_and_needs_a_key(self):
        body = {"requirementCode": "1.1", "statement": "s", "heading": "h", "text": SECTION, "checkpoints": CHECKPOINTS}
        with patch.object(settings, "SERVICE_KEY", KEY), patch.object(settings, "API_KEY", ""):
            self.assertEqual(self.client.post("/internal/accreditation/sar/rubric", json=body, headers=self.headers).status_code, 503)
        answer = rb.LlmRubric(findings=[finding("1.1.a", "addressed", ["PLO được xây dựng theo thang Bloom."])])
        with patch.object(settings, "SERVICE_KEY", KEY), patch.object(settings, "API_KEY", "x"), \
                patch.object(rb.llm, "structured", return_value=answer):
            response = self.client.post("/internal/accreditation/sar/rubric", json=body, headers=self.headers)
            self.assertEqual(response.status_code, 200, response.text)
            self.assertEqual(response.json()["usage"], {"inputTokens": 0, "outputTokens": 0, "calls": 0})  # patched call reports nothing
            bad = self.client.post("/internal/accreditation/sar/rubric", json={**body, "checkpoints": []}, headers=self.headers)
            self.assertEqual(bad.status_code, 400)
            config = self.client.get("/internal/accreditation/configuration", headers=self.headers).json()
            self.assertEqual(config["rubricPromptVersion"], "sar-rubric/1")

    def test_evidence_route_reads_the_file(self):
        answer = ev.LlmEvidenceAnalysis(summary="Quyết định ban hành quy chế đánh giá.", docType="decision_regulation", requirements=[])
        request = json.dumps({"title": "Quy chế", "requirements": [{"code": "4.2", "statement": "s"}]})
        with patch.object(settings, "SERVICE_KEY", KEY), patch.object(settings, "API_KEY", "x"), \
                patch.object(ev.llm, "structured", return_value=answer) as call:
            response = self.client.post("/internal/accreditation/evidence/analyze", headers=self.headers,
                                        files={"file": ("e.md", EvidenceAnalysisTests.text, "text/markdown")}, data={"request": request})
            self.assertEqual(response.status_code, 200, response.text)
            self.assertEqual(response.json()["docType"], "decision_regulation")
            self.assertIn("phúc khảo", call.call_args.args[3]["text"])
            bad = self.client.post("/internal/accreditation/evidence/analyze", headers=self.headers,
                                   files={"file": ("e.md", "x", "text/markdown")}, data={"request": "{}"})
            self.assertEqual(bad.status_code, 400)
            empty = self.client.post("/internal/accreditation/evidence/analyze", headers=self.headers,
                                     files={"file": ("e.md", "  . ", "text/markdown")}, data={"request": request})
            self.assertEqual(empty.status_code, 502)


class IndexTests(unittest.TestCase):
    """Knowledge base ingestion taken over from SV5: same chunking, embeddings on LLM_BASE_URL, token usage reported."""

    def setUp(self):
        self.client = TestClient(app)
        self.headers = {"X-Service-Key": KEY}

    def fake_provider(self, seen):
        class Response:
            status_code = 200

            def __init__(self, body):
                self.body = body

            def json(self):
                return self.body

        class Client:
            def __init__(self, *a, **kw): pass
            def __enter__(self): return self
            def __exit__(self, *a): return False

            def post(self, url, json=None, **kw):
                seen.append(url)
                return Response({"usage": {"prompt_tokens": 7 * len(json["input"])},
                                 "data": [{"index": i, "embedding": [0.1, 0.2, float(i)]} for i in range(len(json["input"]))]})
        return Client

    def test_embeddings_use_the_configured_endpoint_and_count_tokens(self):
        from modules.sv4.accreditation.ai.indexing import embeddings
        seen = []
        chunks = [{"text": f"đoạn {i}"} for i in range(40)]
        with patch.object(settings, "API_KEY", "x"), patch.object(settings, "LLM_BASE_URL", "http://fake/v1"), \
                patch.object(embeddings.httpx, "Client", self.fake_provider(seen)):
            with llm.tracking() as usage:
                dimension = embeddings.embed(chunks, "m", __import__("time").monotonic() + 60)
        self.assertEqual(dimension, 3)
        self.assertEqual(seen, ["http://fake/v1/embeddings"] * 2)  # batches of 32
        self.assertTrue(all(len(c["embedding"]) == 3 for c in chunks))
        self.assertEqual(usage, {"inputTokens": 280, "outputTokens": 0, "calls": 2})

    def test_chunking_is_the_sv5_algorithm(self):
        from modules.sv4.accreditation.ai.indexing import chunking as mine
        from modules.sv5.knowledge.ai import chunking as theirs
        sections = [{"text": ("Quy chế đánh giá học phần. " * 150).strip(), "locator": "Trang 1"}, {"text": "Ngắn.", "locator": "Trang 2"}]
        self.assertEqual(mine.chunk(sections), theirs.chunk(sections))
        self.assertEqual(mine.PIPELINE_VERSION, theirs.PIPELINE_VERSION)

    def test_texts_route_embeds_given_chunks(self):
        from modules.sv4.accreditation.ai import routes
        body = {"model": settings.EMBEDDING_MODEL, "chunks": [
            {"ordinal": 1, "text": "Tiêu chí 4.2. Quy chế đánh giá được công bố.", "locator": "Trang 37", "startOffset": 0, "embedding": None},
            {"ordinal": 2, "text": "| Năm | Số học phần |\n| 2025 | 42 |", "locator": "Trang 38", "startOffset": 0}]}
        seen = []
        with patch.object(settings, "SERVICE_KEY", KEY), patch.object(settings, "API_KEY", "x"), \
                patch.object(routes.kb_embeddings.httpx, "Client", self.fake_provider(seen)):
            response = self.client.post("/internal/accreditation/index/texts", json=body, headers=self.headers)
            self.assertEqual(response.status_code, 200, response.text)
            result = response.json()
            self.assertEqual(result["pipelineVersion"], "sv4-sar-structure/1")
            self.assertEqual([c["locator"] for c in result["chunks"]], ["Trang 37", "Trang 38"])
            self.assertEqual(result["usage"]["inputTokens"], 14)
            wrong = self.client.post("/internal/accreditation/index/texts", json={**body, "model": "other"}, headers=self.headers)
            self.assertEqual(wrong.status_code, 409)
            gaps = self.client.post("/internal/accreditation/index/texts", headers=self.headers,
                                    json={**body, "chunks": [dict(body["chunks"][0], ordinal=2)]})
            self.assertEqual(gaps.status_code, 400)
            config = self.client.get("/internal/accreditation/configuration", headers=self.headers).json()
            self.assertEqual((config["embeddingConfigured"], config["embeddingModel"]), (True, settings.EMBEDDING_MODEL))
        with patch.object(settings, "SERVICE_KEY", KEY), patch.object(settings, "API_KEY", ""):
            self.assertEqual(self.client.post("/internal/accreditation/index/texts", json=body, headers=self.headers).status_code, 503)

    def test_document_route_extracts_chunks_and_embeds(self):
        from modules.sv4.accreditation.ai import routes
        text = "Quy chế phúc khảo bài thi. " * 80
        seen = []
        with patch.object(settings, "SERVICE_KEY", KEY), patch.object(settings, "API_KEY", "x"), \
                patch.object(routes.kb_embeddings.httpx, "Client", self.fake_provider(seen)):
            response = self.client.post("/internal/accreditation/index/document", headers=self.headers,
                                        files={"file": ("e.md", text, "text/markdown")}, data={"model": settings.EMBEDDING_MODEL})
        self.assertEqual(response.status_code, 200, response.text)
        result = response.json()
        self.assertEqual(result["pipelineVersion"], "python-ocr-v1/1200-150")
        self.assertEqual(len(result["chunks"]), 2)
        self.assertEqual(result["chunks"][0]["locator"], "Văn bản")


if __name__ == "__main__":
    unittest.main()


def report_body(**changes):
    body = {
        "programName": "Khoa học máy tính", "frameworkVersion": "4.0", "criterionCode": "1", "criterionTitle": "Kết quả học tập mong đợi",
        "requirements": [{"code": "1.1", "statement": "ELO được xây dựng theo thang Bloom.", "status": "covered", "checkpoints": ["ELO theo thang Bloom"]}],
        "sources": [{"ref": "E12", "title": "Quyết định ban hành CTĐT", "kind": "document", "requirements": ["1.1"]},
                    {"ref": "D1", "title": "Chuẩn đầu ra", "kind": "fact", "detail": "CTĐT có 10 PLO."}],
        "sarClaims": [],
    }
    body.update(changes)
    return body


def statement(text, *refs):
    return rp.LlmStatement(text=text, refs=list(refs))


def report_answer(situation=None, strengths=None, rating=5):
    return rp.LlmSection(situation=situation if situation is not None else [statement("CTĐT có 10 PLO [D1].", "D1", "E99")],
                         strengths=strengths if strengths is not None else [statement("PLO được ban hành chính thức.", "e12")],
                         weaknesses=[statement("Chưa khảo sát bên liên quan.")], improvements=[statement("Khảo sát định kỳ.")],
                         missingEvidence=["Biên bản khảo sát", "Biên bản khảo sát", " "], rating=rating, ratingRationale="Đạt yêu cầu.")


class ReportTests(unittest.TestCase):
    def test_unoffered_references_are_dropped_and_markers_stripped(self):
        with patch.object(rp.llm, "structured", return_value=report_answer()):
            result = rp.write(rp.ReportRequest(**report_body()))
        self.assertEqual(result["situation"][0]["refs"], ["D1"])
        self.assertNotIn("[D1]", result["situation"][0]["text"])
        self.assertEqual(result["strengths"][0]["refs"], ["E12"])
        self.assertEqual(result["dropped"], 1)
        self.assertEqual(result["missingEvidence"], ["Biên bản khảo sát"])
        self.assertEqual(result["rating"], 5)
        self.assertEqual(result["promptVersion"], "aun-report/1")

    def test_a_draft_without_supported_statements_is_rated_at_most_three(self):
        answer = report_answer(situation=[statement("Khoa có quy trình.", "E77")], strengths=[], rating=6)
        with patch.object(rp.llm, "structured", return_value=answer):
            result = rp.write(rp.ReportRequest(**report_body()))
        self.assertEqual(result["rating"], 3)
        self.assertEqual(result["situation"][0]["refs"], [])
        self.assertIn("hạ mức", result["ratingRationale"])

    def test_bad_requests_are_refused(self):
        twice = report_body(sources=[{"ref": "E1", "title": "a", "kind": "document"}, {"ref": "E1", "title": "b", "kind": "document"}])
        with self.assertRaises(SarError):
            rp.write(rp.ReportRequest(**twice))
        other = report_body(requirements=[{"code": "2.1", "statement": "s", "status": "empty"}])
        with self.assertRaises(SarError):
            rp.write(rp.ReportRequest(**other))
        with patch.object(rp.llm, "structured", side_effect=TruncatedError("cut")):
            with self.assertRaises(SarError):
                rp.write(rp.ReportRequest(**report_body()))

    def test_report_route(self):
        client, headers = TestClient(app), {"X-Service-Key": KEY}
        with patch.object(settings, "SERVICE_KEY", KEY), patch.object(settings, "API_KEY", ""):
            self.assertEqual(client.post("/internal/accreditation/report/criterion", json=report_body(), headers=headers).status_code, 503)
        with patch.object(settings, "SERVICE_KEY", KEY), patch.object(settings, "API_KEY", "x"), \
                patch.object(rp.llm, "structured", return_value=report_answer()):
            response = client.post("/internal/accreditation/report/criterion", json=report_body(), headers=headers)
            self.assertEqual(response.status_code, 200, response.text)
            self.assertIn("usage", response.json())
            bad = client.post("/internal/accreditation/report/criterion", json=report_body(requirements=[]), headers=headers)
            self.assertEqual(bad.status_code, 400)
            config = client.get("/internal/accreditation/configuration", headers=headers).json()
            self.assertEqual(config["reportPromptVersion"], "aun-report/1")
