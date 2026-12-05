"""Blank label sheets for the evaluation, made WITHOUT any AI output (so labelling stays blind).

    python -I make_gold_templates.py rubric --requirements 1.1,1.2,2.1 --out gold/rubric_SAR-A.csv
    python -I make_gold_templates.py evidence --evidence evidence.json --out gold/evidence.csv

The rubric sheet lists the checkpoints of the chosen requirements from the rubric seed; fill gold_status with
addressed / partial / missing while reading the SAR itself. The evidence sheet lists id and title only (never the AI's
type or summary); fill gold_doc_type with one of the types below, and summary_faithfulness_1_5 after reading the AI summary
(5 = everything it says is in the document, 1 = mostly invented).
"""
import argparse
import csv
import json
from pathlib import Path

SEED = Path(__file__).resolve().parents[2] / "backend" / "infrastructure" / "Persistence" / "Seeding" / "Data" / "AunQaProgramme4Rubric.json"
DOC_TYPES = ["decision_regulation", "programme_spec", "syllabus", "meeting_minutes", "survey_feedback", "report", "exam_rubric", "plan",
             "statistics", "other"]


def rubric(requirements: list[str], out: Path) -> None:
    seed = json.loads(SEED.read_text(encoding="utf-8"))
    chosen = [r for r in seed["Requirements"] if not requirements or r["Code"] in requirements]
    unknown = set(requirements) - {r["Code"] for r in chosen}
    if unknown:
        raise SystemExit(f"Không có yêu cầu: {sorted(unknown)}")
    with out.open("w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(["requirement", "checkpoint", "checkpoint_text", "gold_status", "gold_note", "labeller"])
        for r in chosen:
            for i, c in enumerate(r["Checkpoints"]):
                w.writerow([r["Code"], f"{r['Code']}.{chr(97 + i)}", c["Text"], "", "", ""])
    print(f"{out}: {sum(len(r['Checkpoints']) for r in chosen)} ý của {len(chosen)} yêu cầu")


def evidence(source: Path, out: Path) -> None:
    data = json.loads(source.read_text(encoding="utf-8-sig"))
    items = [e for e in (data["items"] if isinstance(data, dict) else data) if e["kind"] == "document"]
    with out.open("w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(["evidence_id", "title", "file_name", "gold_doc_type", "summary_faithfulness_1_5", "note"])
        for e in items:
            w.writerow([e["id"], e["title"], e.get("fileName") or "", "", "", ""])
    print(f"{out}: {len(items)} minh chứng tài liệu. Loại hợp lệ: {', '.join(DOC_TYPES)}")


def main() -> None:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = p.add_subparsers(dest="kind", required=True)
    r = sub.add_parser("rubric")
    r.add_argument("--requirements", default="", help="mã yêu cầu, cách nhau bằng dấu phẩy; bỏ trống = cả 53")
    r.add_argument("--out", required=True, type=Path)
    e = sub.add_parser("evidence")
    e.add_argument("--evidence", required=True, type=Path)
    e.add_argument("--out", required=True, type=Path)
    a = p.parse_args()
    a.out.parent.mkdir(parents=True, exist_ok=True)
    if a.kind == "rubric":
        rubric([x.strip() for x in a.requirements.split(",") if x.strip()], a.out)
    else:
        evidence(a.evidence, a.out)


if __name__ == "__main__":
    main()
