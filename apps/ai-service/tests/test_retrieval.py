import app  # Initialize the repository module path for native test execution.
import unittest
from unittest.mock import patch
from fastapi.testclient import TestClient
from app.main import app
from modules.sv5.knowledge.ai import retrieval as r
from modules.sv5.knowledge.ai import settings
from modules.sv5.knowledge.ai.errors import PipelineError


class RetrievalTests(unittest.TestCase):
    def request(self):
        return r.AnswerRequest(question="Điều kiện tốt nghiệp?", candidates=[
            r.Evidence(key="a", title="Quy chế", locator="Trang 2", text="Sinh viên cần hoàn thành 150 tín chỉ."),
            r.Evidence(key="b", title="Quy chế", locator="Trang 1", text="Trường có thư viện.")])

    def test_cosine_orders_by_meaning_not_input_order(self):
        result = r.semantic_rank(r.RankRequest(query=[1, 0], chunks=[
            r.VectorChunk(key="wrong", embedding=[0, 1]), r.VectorChunk(key="right", embedding=[2, 0])]))
        self.assertEqual(result[0], {"key": "right", "score": 1})

    def test_dimension_mismatch_and_zero_vectors_rejected(self):
        for query, vector in [([1, 0], [1]), ([0, 0], [1, 0]), ([1, 0], [0, 0])]:
            with self.assertRaises(PipelineError):
                r.semantic_rank(r.RankRequest(query=query, chunks=[r.VectorChunk(key="x", embedding=vector)]))

    # The models see candidates as c1, c2… in request order: here c1 is "a" and c2 is "b".
    def test_reranking_filters_irrelevant_and_preserves_exact_quote(self):
        ranking = r.RerankResult(results=[r.Relevance(key="c2", score=0, quote=""),
            r.Relevance(key="c1", score=4, quote="150 tín chỉ")])
        answer = r.GroundedAnswer(parts=[r.AnswerPart(text="Cần hoàn thành 150 tín chỉ.",
            citations=[r.Reference(key="c1", quote="150 tín chỉ")])])
        with patch.object(r, "structured", side_effect=[ranking, answer]) as call:
            result = r.answer(self.request())
            self.assertEqual(len(call.call_args.args[3]["evidence"]), 1)
            self.assertEqual(result["parts"][0]["citations"][0]["key"], "a")

    def test_models_see_short_ids_and_the_answer_keeps_chunk_keys(self):
        # Seen live: copying 24 "<32 hex>:<ordinal>" keys, the reranker returned "<hex>:<hex>:92".
        key = "4f19edddc267423093013269e3006848:92"
        request = r.AnswerRequest(question="Điều kiện tốt nghiệp?", candidates=[
            r.Evidence(key=key, title="SAR", locator="Trang 66", text="Sinh viên cần hoàn thành 150 tín chỉ.")])
        ranking = r.RerankResult(results=[r.Relevance(key="c1", score=4, quote="150 tín chỉ")])
        answer = r.GroundedAnswer(parts=[r.AnswerPart(text="150 tín chỉ.", citations=[r.Reference(key="c1", quote="150 tín chỉ")])])
        with patch.object(r, "structured", side_effect=[ranking, answer]) as call:
            result = r.answer(request)
            for sent in call.call_args_list:
                self.assertNotIn(key, str(sent.args[3]))
            self.assertEqual(call.call_args_list[0].args[3]["candidates"][0]["key"], "c1")
            self.assertEqual(result["parts"][0]["citations"], [{"key": key, "quote": "150 tín chỉ"}])

    def test_no_relevant_evidence_never_generates_answer(self):
        ranking = r.RerankResult(results=[r.Relevance(key=k, score=1, quote="") for k in ["c1", "c2"]])
        with patch.object(r, "structured", return_value=ranking) as call:
            self.assertEqual(r.answer(self.request())["parts"], [])
            self.assertEqual(call.call_count, 1)

    def test_invented_or_repeated_rerank_key_rejected(self):
        # A raw chunk key is not one of the ids the model was shown.
        for results in [[r.Relevance(key="c9", score=4, quote="150 tín chỉ")],
                        [r.Relevance(key="a", score=4, quote="150 tín chỉ")],
                        [r.Relevance(key="c1", score=4, quote="150 tín chỉ"), r.Relevance(key="c1", score=0, quote="")]]:
            with patch.object(r, "structured", return_value=r.RerankResult(results=results)), self.assertRaises(PipelineError):
                r.answer(self.request())

    def test_fabricated_rerank_quote_drops_the_candidate_and_never_reaches_the_answer(self):
        ranking = r.RerankResult(results=[r.Relevance(key="c1", score=4, quote="999 tín chỉ"), r.Relevance(key="c2", score=0, quote="")])
        with patch.object(r, "structured", return_value=ranking) as call:
            self.assertEqual(r.answer(self.request())["parts"], [])
            self.assertEqual(call.call_count, 1)

    def test_candidates_the_reranker_skips_score_zero(self):
        # Seen live with 24 SAR passages: the model returned only the one relevant candidate.
        ranking = r.RerankResult(results=[r.Relevance(key="c1", score=4, quote="150 tín chỉ")])
        answer = r.GroundedAnswer(parts=[r.AnswerPart(text="Cần hoàn thành 150 tín chỉ.",
            citations=[r.Reference(key="c1", quote="150 tín chỉ")])])
        with patch.object(r, "structured", side_effect=[ranking, answer]) as call:
            result = r.answer(self.request())
            self.assertEqual([e["key"] for e in call.call_args.args[3]["evidence"]], ["c1"])
            self.assertEqual(result["parts"][0]["citations"][0]["key"], "a")

    def test_retyped_whitespace_publishes_the_exact_source_span(self):
        # Seen live: a quote from a SAR table carried the two characters backslash-n where the source has a newline.
        text = "Tỷ lệ thôi học:\n| Năm | CTĐT |\n| 2021 | 0,86% |"
        request = r.AnswerRequest(question="Tỷ lệ thôi học?", candidates=[r.Evidence(key="a", title="SAR", locator="Trang 94", text=text)])
        retyped = "| Năm | CTĐT |\\n| 2021 |  0,86% |"
        ranking = r.RerankResult(results=[r.Relevance(key="c1", score=4, quote=retyped)])
        answer = r.GroundedAnswer(parts=[r.AnswerPart(text="Năm 2021 là 0,86%.", citations=[r.Reference(key="c1", quote=retyped)])])
        with patch.object(r, "structured", side_effect=[ranking, answer]):
            quote = r.answer(request)["parts"][0]["citations"][0]["quote"]
            self.assertEqual(quote, "Năm | CTĐT |\n| 2021 | 0,86%")
            self.assertIn(quote, text)
        # Seen live: the bullet "●" came back as a control character.
        source = "liên tục.\n● Các giải pháp cải tiến:"
        self.assertEqual(r.verbatim("liên tục.\n\x1f Các giải pháp cải tiến:", source), "liên tục.\n● Các giải pháp cải tiến:")
        # Seen live on every run of the dropout question: the SAR's inline evidence markers left out of the quote.
        source = "Nhà trường và Khoa [16,21,13,33] đã triển khai, về giám sát kết quả học tập của SV [thiếu MC], tính tỷ lệ"
        self.assertEqual(r.verbatim("Nhà trường và Khoa đã triển khai, về giám sát kết quả học tập của SV, tính tỷ lệ", source), source)
        self.assertIsNone(r.verbatim("Nhà trường và Khoa 16 đã triển khai", source))

    def test_verbatim_never_returns_text_outside_the_source(self):
        text = "Sinh viên cần hoàn thành 150 tín chỉ."
        for quote in ["", "  ", "\\n", "150 tín", "hoàn thành 999 tín chỉ", "tín chỉ 150", "150tín chỉ"]:
            span = r.verbatim(quote, text)
            self.assertTrue(span is None or (span.strip() and span in text), quote)
        self.assertIsNone(r.verbatim("hoàn thành 999 tín chỉ", text))
        self.assertEqual(r.verbatim("hoàn  thành\\n150", text), "hoàn thành 150")

    def test_elided_quote_becomes_one_citation_per_piece(self):
        # Seen live: two sentences of a SAR passage joined with "...".
        text = "Đến năm 2025, tỷ lệ giảng viên là TS trên 50%.\nPhấn đấu có thêm GVC. Bộ môn đang xây dựng đề án cử cán bộ đi làm tiến sĩ."
        request = r.AnswerRequest(question="Mục tiêu tiến sĩ?", candidates=[r.Evidence(key="a", title="SAR", locator="Trang 67", text=text)])
        elided = "tỷ lệ giảng viên là TS trên 50%... Bộ môn đang xây dựng đề án cử cán bộ đi làm tiến sĩ."
        ranking = r.RerankResult(results=[r.Relevance(key="c1", score=4, quote=elided)])
        answer = r.GroundedAnswer(parts=[r.AnswerPart(text="Mục tiêu trên 50% TS.", citations=[r.Reference(key="c1", quote=elided)])])
        with patch.object(r, "structured", side_effect=[ranking, answer]):
            citations = r.answer(request)["parts"][0]["citations"]
        self.assertEqual(citations, [{"key": "a", "quote": "tỷ lệ giảng viên là TS trên 50%"},
            {"key": "a", "quote": "Bộ môn đang xây dựng đề án cử cán bộ đi làm tiến sĩ."}])
        self.assertEqual(r.spans("tỷ lệ giảng viên là TS trên 50%…", text), ["tỷ lệ giảng viên là TS trên 50%."])
        for quote in ["tỷ lệ giảng viên là TS trên 50%... Bộ môn đã có 20 tiến sĩ", "tỷ lệ giảng viên … 99%", "...", "không có trong nguồn"]:
            self.assertIsNone(r.spans(quote, text), quote)

    def test_condensed_rerank_quote_still_selects_but_invented_figures_do_not(self):
        text = "Nhằm cải tiến, Nhà trường đã triển khai nhiều giải pháp: điều chỉnh phiếu đánh giá cá nhân [E-Office] theo hướng lượng hóa rõ hơn, triển khai dashboard KPI từ năm 2025."
        self.assertTrue(r.grounded("Nhà trường đã triển khai nhiều giải pháp: điều chỉnh phiếu đánh giá cá nhân, triển khai dashboard KPI từ năm 2025", text))
        for quote in ["Nhà trường đã triển khai nhiều giải pháp, dashboard KPI từ năm 2023",
                      "Khoa tổ chức hội thảo khởi nghiệp hằng năm cho sinh viên năm nhất"]:
            self.assertFalse(r.grounded(quote, text), quote)
        self.assertFalse(r.grounded("hoàn thành 999 tín chỉ", "Sinh viên cần hoàn thành 150 tín chỉ."))

    def test_short_ids_written_into_the_text_are_removed(self):
        ranking = r.RerankResult(results=[r.Relevance(key="c1", score=4, quote="150 tín chỉ")])
        answer = r.GroundedAnswer(parts=[r.AnswerPart(text="Cần 150 tín chỉ (c1, Tr.2) theo quy chế [c1].",
            citations=[r.Reference(key="c1", quote="150 tín chỉ")])])
        with patch.object(r, "structured", side_effect=[ranking, answer]):
            self.assertEqual(r.answer(self.request())["parts"][0]["text"], "Cần 150 tín chỉ theo quy chế.")

    def test_part_with_an_unverifiable_citation_is_left_out(self):
        ranking = r.RerankResult(results=[r.Relevance(key="c1", score=4, quote="150 tín chỉ"), r.Relevance(key="c2", score=0, quote="")])
        answer = r.GroundedAnswer(parts=[r.AnswerPart(text="Cần 150 tín chỉ.", citations=[r.Reference(key="c1", quote="150 tín chỉ")]),
            r.AnswerPart(text="Cần 999 tín chỉ.", citations=[r.Reference(key="c1", quote="999 tín chỉ")]),
            r.AnswerPart(text="Có thư viện.", citations=[r.Reference(key="c1", quote="150 tín chỉ"), r.Reference(key="c2", quote="thư viện")])])
        with patch.object(r, "structured", side_effect=[ranking, answer]):
            self.assertEqual([p["text"] for p in r.answer(self.request())["parts"]], ["Cần 150 tín chỉ."])

    def test_answer_cannot_cite_excluded_or_fabricated_sources(self):
        ranking = r.RerankResult(results=[r.Relevance(key="c1", score=4, quote="150 tín chỉ"), r.Relevance(key="c2", score=0, quote="")])
        for key, quote in [("c2", "thư viện"), ("c1", "999 tín chỉ"), ("a", "150 tín chỉ")]:
            answer = r.GroundedAnswer(parts=[r.AnswerPart(text="Claim", citations=[r.Reference(key=key, quote=quote)])])
            with patch.object(r, "structured", side_effect=[ranking, answer]), self.assertRaises(PipelineError):
                r.answer(self.request())

    def test_insufficient_evidence_reply_is_an_empty_answer_not_an_error(self):
        ranking = r.RerankResult(results=[r.Relevance(key="c1", score=3, quote="150 tín chỉ")])
        with patch.object(r, "structured", side_effect=[ranking, r.GroundedAnswer(parts=[])]):
            self.assertEqual(r.answer(self.request())["parts"], [])

    def test_keyword_planning_accepts_followup_history(self):
        expected = r.DocumentPlan(question="Điều kiện tốt nghiệp theo Quy chế 2025?", queries=["quy chế 2025", "quy chế"])
        with patch.object(r, "structured", return_value=expected) as call:
            result = r.document_keywords(r.PlanRequest(question="Còn tốt nghiệp thì sao?", history=[r.ChatTurn(role="user", content="Quy chế 2025")]))
            self.assertEqual(result.queries, expected.queries)
            self.assertTrue(call.call_args.args[3]["history"])

    def test_internal_endpoints_require_service_key(self):
        with patch.object(settings, "SERVICE_KEY", "x" * 32), TestClient(app) as client:
            for path in ["document-keywords", "embed-query", "semantic-rank", "answer"]:
                self.assertEqual(client.post("/internal/knowledge/" + path, json={}).status_code, 401)


if __name__ == "__main__":
    unittest.main()
