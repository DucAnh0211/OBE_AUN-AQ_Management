"""Measured evaluation of the SV4 AI (SAR check against the rubric, evidence classification), standard library only.

Inputs are files saved from the API (see README.md): the rubric export of a SAR (GET .../sars/{id}/checks/export),
optionally the AI usage of the round (GET .../accreditations/{id}/ai-usage), the outline (GET .../sars/{id}/outline),
the evidence list (GET .../evidences?status=all) and gold labels made by a person BEFORE looking at the AI output.

    python -I run_eval.py --export export.json [--gold gold/rubric_SAR.csv] [--usage usage.json] [--outline outline.json]
                          [--evidence evidence.json --evidence-gold gold/evidence.csv] [--price-in 0.40 --price-out 1.60]

Prints a Markdown report (paste it into docs/SV4_AI_EVALUATION.md). Prices are USD per million tokens of the model used.
"""
import argparse
import csv
import json
import sys
from collections import Counter

LABELS = ["addressed", "partial", "missing"]
NAMES = {"addressed": "đáp ứng", "partial": "một phần", "missing": "thiếu", "unclear": "cần kiểm tra"}


def flat(text: str) -> str:
    bullets = "●•▪▫◦■□○◆◇❖➢➤►▶✓✔"
    return " ".join("".join("-" if ch in bullets else ch for ch in text).split()).lower()


def load(path: str):
    with open(path, encoding="utf-8-sig") as f:
        return json.load(f)


def read_csv(path: str) -> list[dict]:
    with open(path, encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


def kappa(pairs: list[tuple[str, str]], labels: list[str]) -> float | None:
    n = len(pairs)
    if n == 0:
        return None
    observed = sum(a == b for a, b in pairs) / n
    gold, pred = Counter(a for a, _ in pairs), Counter(b for _, b in pairs)
    expected = sum(gold[l] * pred[l] for l in labels) / (n * n)
    return None if expected == 1 else (observed - expected) / (1 - expected)


def macro_f1(pairs: list[tuple[str, str]], labels: list[str]) -> float:
    scores = []
    for label in labels:
        tp = sum(g == label and p == label for g, p in pairs)
        fp = sum(g != label and p == label for g, p in pairs)
        fn = sum(g == label and p != label for g, p in pairs)
        if tp + fp + fn == 0:
            continue
        precision = tp / (tp + fp) if tp + fp else 0.0
        recall = tp / (tp + fn) if tp + fn else 0.0
        scores.append(0.0 if precision + recall == 0 else 2 * precision * recall / (precision + recall))
    return sum(scores) / len(scores) if scores else 0.0


def pct(part: float, whole: float) -> str:
    return "—" if not whole else f"{100 * part / whole:.1f}%"


def citations(export: dict) -> list[str]:
    """Every stored quote is checked again against the section text it must come from."""
    total, found, located, dropped = 0, 0, 0, 0
    failures = []
    for r in export["requirements"]:
        dropped += r.get("droppedQuotes") or 0
        text = flat(r.get("sectionText") or "")
        for f in r["findings"]:
            for q in f["quotes"]:
                total += 1
                if text and flat(q["text"]) in text:
                    found += 1
                else:
                    failures.append(f"{r['requirementCode']} {f['code']}: {q['text'][:80]}")
                located += q.get("blockId") is not None
    lines = ["## Trích dẫn", "", "| Chỉ số | Giá trị |", "|---|---|",
             f"| Câu trích được lưu | {total} |",
             f"| Có nguyên văn trong phần SAR (kiểm lại độc lập) | {found}/{total} ({pct(found, total)}) |",
             f"| Định vị được tới khối (đoạn/bảng) để mở đúng chỗ | {located}/{total} ({pct(located, total)}) |",
             f"| Câu AI dẫn nhưng không có trong SAR, đã bị loại trước khi lưu | {dropped} ({pct(dropped, dropped + total)} số câu AI đưa ra) |", ""]
    if failures:
        lines += ["Câu không tìm thấy:", *[f"- {x}" for x in failures[:20]], ""]
    return lines


def coverage(export: dict) -> list[str]:
    statuses = Counter(r.get("status") or "not_checked" for r in export["requirements"])
    findings = Counter(f["aiStatus"] for r in export["requirements"] if r.get("status") == "done" for f in r["findings"])
    reviewed = sum(f.get("reviewerStatus") is not None for r in export["requirements"] for f in r["findings"])
    n = sum(findings.values())
    lines = ["## Độ phủ của lượt chấm", "", "| Trạng thái yêu cầu | Số yêu cầu |", "|---|---|"]
    lines += [f"| {k} | {v} |" for k, v in sorted(statuses.items())]
    lines += ["", f"Kết luận của AI trên {n} ý của các yêu cầu SAR có viết (status done): "
              + ", ".join(f"{NAMES[k]} {v} ({pct(v, n)})" for k, v in sorted(findings.items())) + f". Người duyệt đã kết luận {reviewed} ý.", ""]
    return lines


def agreement(export: dict, gold_rows: list[dict]) -> list[str]:
    ai = {(r["requirementCode"], f["code"]): f["aiStatus"] for r in export["requirements"] for f in r["findings"]}
    gold = {(g["requirement"].strip(), g["checkpoint"].strip()): g["gold_status"].strip().lower() for g in gold_rows
            if g.get("gold_status", "").strip()}
    bad = [k for k, v in gold.items() if v not in LABELS]
    if bad:
        sys.exit(f"gold_status phải là addressed/partial/missing: {bad[:5]}")
    keys = sorted(k for k in gold if k in ai)
    missing_ai = sorted(k for k in gold if k not in ai)
    # "unclear" is not a verdict: it counts as a disagreement, and is also reported on its own.
    pairs = [(gold[k], ai[k]) for k in keys]
    decided = [(g, p) for g, p in pairs if p != "unclear"]
    lines = ["## Độ khớp với nhãn của người", "",
             f"{len(keys)} ý có nhãn chuẩn ({len({k[0] for k in keys})} yêu cầu); {len(missing_ai)} ý có nhãn nhưng chưa được AI chấm.", "",
             "| Chỉ số | Giá trị |", "|---|---|",
             f"| Accuracy (unclear tính là sai) | {pct(sum(g == p for g, p in pairs), len(pairs))} |",
             f"| Accuracy trên các ý AI kết luận được | {pct(sum(g == p for g, p in decided), len(decided))} |",
             f"| Macro-F1 (3 nhãn) | {macro_f1(pairs, LABELS):.3f} |",
             f"| Cohen's κ | {'—' if (k := kappa(pairs, LABELS + ['unclear'])) is None else f'{k:.3f}'} |",
             f"| Tỷ lệ AI trả 'cần kiểm tra' | {pct(sum(p == 'unclear' for _, p in pairs), len(pairs))} |"]
    by_requirement = {}
    for (req, _), (g, p) in zip(keys, pairs):
        by_requirement.setdefault(req, []).append(g == p)
    lines.append(f"| Yêu cầu khớp hoàn toàn mọi ý | {sum(all(v) for v in by_requirement.values())}/{len(by_requirement)} |")
    lines += ["", "Ma trận nhầm lẫn (hàng: nhãn người, cột: AI):", "", "| | " + " | ".join(NAMES[l] for l in LABELS + ["unclear"]) + " |",
              "|---|" + "---|" * 4]
    for g in LABELS:
        lines.append(f"| {NAMES[g]} | " + " | ".join(str(sum(1 for a, b in pairs if a == g and b == p)) for p in LABELS + ["unclear"]) + " |")
    # Over-claiming is the costly error for a SAR check: the AI says "addressed" where the person found it missing.
    lines += ["", f"AI nói 'đáp ứng' nhưng người chấm 'thiếu': {sum(1 for g, p in pairs if g == 'missing' and p == 'addressed')} ý.", ""]
    return lines


def usage(rows: list[dict], price_in: float | None, price_out: float | None) -> list[str]:
    lines = ["## Chi phí và thời gian", "", "| Việc | Model | Lượt | Lời gọi LLM | Token vào | Token ra | Thời gian (s) | USD ước tính |",
             "|---|---|---|---|---|---|---|---|"]
    for u in rows:
        cost = "—" if price_in is None or price_out is None else f"{(u['inputTokens'] * price_in + u['outputTokens'] * price_out) / 1e6:.4f}"
        lines.append(f"| {u['operation']} | {u['model']} | {u['records']} | {u['calls']} | {u['inputTokens']:,} | {u['outputTokens']:,} "
                     f"| {u['durationMs'] / 1000:.0f} | {cost} |")
    lines += ["", "Lượt bị lỗi không được ghi; chi phí thật có thể cao hơn một chút.", ""]
    return lines


def outline(nodes: list[dict]) -> list[str]:
    reviewed = [n for n in nodes if n.get("kind")]
    same = [n for n in reviewed if n["kind"] == n["suggestedKind"] and n.get("code") == n.get("suggestedCode")]
    high = [n for n in reviewed if n["confidence"] >= 0.8]
    high_same = [n for n in high if n in same]
    return ["## Ghép mục lục (không dùng LLM)", "", "| Chỉ số | Giá trị |", "|---|---|",
            f"| Mục đã được người xác nhận | {len(reviewed)}/{len(nodes)} |",
            f"| Gợi ý tự động trùng với chỗ người xác nhận | {len(same)}/{len(reviewed)} ({pct(len(same), len(reviewed))}) |",
            f"| Trong các gợi ý tin cậy cao (≥ 0,8) | {len(high_same)}/{len(high)} ({pct(len(high_same), len(high))}) |", ""]


def evidence(items: list[dict], gold_rows: list[dict]) -> list[str]:
    ai = {str(e["id"]): e for e in items}
    pairs, faithful = [], []
    for g in gold_rows:
        e = ai.get(g["evidence_id"].strip())
        if not e or not e.get("aiDocType"):
            continue
        if g.get("gold_doc_type", "").strip():
            pairs.append((g["gold_doc_type"].strip(), e["aiDocType"]))
        if g.get("summary_faithfulness_1_5", "").strip():
            faithful.append(int(g["summary_faithfulness_1_5"]))
    labels = sorted({x for p in pairs for x in p})
    return ["## Phân loại và tóm tắt minh chứng", "", "| Chỉ số | Giá trị |", "|---|---|",
            f"| Minh chứng có nhãn loại | {len(pairs)} |",
            f"| Accuracy loại tài liệu | {pct(sum(a == b for a, b in pairs), len(pairs))} |",
            f"| Macro-F1 loại tài liệu | {macro_f1(pairs, labels):.3f} |",
            f"| Điểm trung thực của tóm tắt (1–5, trung bình) | {'—' if not faithful else f'{sum(faithful) / len(faithful):.2f} trên {len(faithful)} tóm tắt'} |", ""]


def main() -> None:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--export", required=True)
    p.add_argument("--gold")
    p.add_argument("--usage")
    p.add_argument("--outline")
    p.add_argument("--evidence")
    p.add_argument("--evidence-gold")
    p.add_argument("--price-in", type=float)
    p.add_argument("--price-out", type=float)
    a = p.parse_args()
    export = load(a.export)
    report = [f"# Đánh giá AI SV4 · SAR {export['sarId']} (xuất lúc {export['exportedAt']})", ""]
    report += coverage(export) + citations(export)
    if a.gold:
        report += agreement(export, read_csv(a.gold))
    if a.outline:
        report += outline(load(a.outline))
    if a.evidence and a.evidence_gold:
        data = load(a.evidence)
        report += evidence(data["items"] if isinstance(data, dict) else data, read_csv(a.evidence_gold))
    if a.usage:
        report += usage(load(a.usage), a.price_in, a.price_out)
    sys.stdout.reconfigure(encoding="utf-8")
    print("\n".join(report))


if __name__ == "__main__":
    main()
