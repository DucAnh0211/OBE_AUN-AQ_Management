import { useEffect, useState } from "react";
import { Alert, errorInfo } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { CheckpointFinding, RequirementCheck, ReviewerFindingStatus, RubricQuote } from "../types";
import { checkLabels, Chip, findingHints, findingLabels, useDossier } from "./dossier-ui";

const reviewerOptions: ReviewerFindingStatus[] = ["addressed", "partial", "missing"];

// The SAR check of one requirement against its rubric: one row per checkpoint with the AI verdict, its rationale and the
// verbatim quotes it rests on (each opens the SAR at that place), and the reviewer's own verdict, kept apart from the AI's.
export function RubricChecklist({ sarId, check, hasSection, onChanged, onOpenQuote }: {
  sarId: number; check: RequirementCheck | null; hasSection: boolean;
  onChanged: (check: RequirementCheck) => void; onOpenQuote: (quote: RubricQuote) => void;
}) {
  const { canWrite } = useDossier();
  if (!check) return <div className="dossier-rubric">
    <h3>Chấm SAR theo rubric</h3>
    <p className="muted-text">{!canWrite ? "Tiêu chí này chưa được chấm theo các ý kiểm tra của Guide AUN-QA."
      : hasSection ? "Chưa chấm. “Phân tích tiêu chí này (AI)” sẽ tách claim rồi chấm từng ý kiểm tra của tiêu chí, mỗi kết luận kèm câu trích nguyên văn."
      : "SAR không có phần viết cho tiêu chí này. “Phân tích tất cả” ở tab SAR sẽ ghi mọi ý là thiếu mà không cần gọi AI."}</p>
  </div>;
  const c = check.counts;
  return <div className="dossier-rubric">
    <h3>Chấm SAR theo rubric · {c.addressed}/{c.total} ý đáp ứng</h3>
    <div className="dossier-rubric__bar">
      <Chip kind="check" value={check.status} label={checkLabels[check.status]} />
      {c.partial > 0 && <span>{c.partial} một phần</span>}
      {c.missing > 0 && <span>{c.missing} thiếu</span>}
      {c.unclear > 0 && <span>{c.unclear} cần người kiểm tra</span>}
      {c.reviewed > 0 && <span>{c.reviewed} ý đã được người duyệt kết luận</span>}
      {canWrite && check.model && <span>· {check.model} ({check.promptVersion}, {check.rubricVersion})</span>}
      {canWrite && check.droppedQuotes > 0 && <span title="Câu AI dẫn nhưng không có nguyên văn trong SAR; đã bị loại trước khi lưu">· {check.droppedQuotes} câu trích sai đã loại</span>}
    </div>
    {!canWrite && check.status === "done" && c.reviewed < c.total && <p className="dossier-note">
      {c.reviewed === 0 ? "Các kết luận dưới đây do AI đề xuất, chưa được người duyệt xác nhận." : "Ý ghi “AI” là kết luận AI đề xuất, chưa được người duyệt xác nhận."}
      {" "}Bấm vào câu trích để xem đoạn SAR tương ứng.</p>}
    {canWrite && check.error && <p className="dossier-note">{check.error}</p>}
    <ol className="dossier-rubric__list">
      {check.findings.map((f) => <Finding key={f.id} sarId={sarId} finding={f} onChanged={onChanged} onOpenQuote={onOpenQuote} />)}
    </ol>
  </div>;
}

function Finding({ sarId, finding, onChanged, onOpenQuote }: {
  sarId: number; finding: CheckpointFinding; onChanged: (check: RequirementCheck) => void; onOpenQuote: (quote: RubricQuote) => void;
}) {
  const { id, canWrite } = useDossier();
  const [status, setStatus] = useState<ReviewerFindingStatus | "">(finding.reviewerStatus ?? "");
  const [note, setNote] = useState(finding.reviewerNote ?? "");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  useEffect(() => { setStatus(finding.reviewerStatus ?? ""); setNote(finding.reviewerNote ?? ""); }, [finding.reviewerStatus, finding.reviewerNote]);
  const dirty = status !== (finding.reviewerStatus ?? "") || (status !== "" && note !== (finding.reviewerNote ?? ""));

  async function save() {
    setBusy(true); setError("");
    try { onChanged(await dossierApi.reviewFinding(id, sarId, finding.id, status || null, status ? note.trim() || null : null)); }
    catch (caught) { setError(errorInfo(caught).message); }
    finally { setBusy(false); }
  }

  return <li className={`dossier-rubric__item dossier-rubric__item--${finding.effectiveStatus}`}>
    <div className="dossier-rubric__head">
      <span className="dossier-rubric__code">{finding.code}</span>
      <span className="dossier-rubric__text">{finding.text}</span>
      <Chip kind="finding" value={finding.effectiveStatus} label={findingLabels[finding.effectiveStatus]} title={findingHints[finding.effectiveStatus]} />
      <small className="muted-text">{finding.reviewerStatus ? "người duyệt" : "AI"}</small>
    </div>
    <p className="dossier-rubric__why">AI: {findingLabels[finding.aiStatus]}. {finding.aiRationale}</p>
    {finding.quotes.length > 0 && <ul className="dossier-rubric__quotes">{finding.quotes.map((q, i) => <li key={i}>
      <button type="button" className="link-button" onClick={() => onOpenQuote(q)} title="Mở SAR tại chỗ này">“{q.text}”</button>
      {q.locator && <small className="muted-text"> · {q.locator}</small>}
    </li>)}</ul>}
    {finding.reviewerNote && !canWrite && <p className="dossier-rubric__why">Ghi chú người duyệt: {finding.reviewerNote}</p>}
    {canWrite && <div className="dossier-rubric__review">
      <select value={status} disabled={busy} onChange={(e) => setStatus(e.target.value as ReviewerFindingStatus | "")}
        aria-label={`Kết luận của người duyệt cho ý ${finding.code}`}>
        <option value="">Theo AI</option>
        {reviewerOptions.map((s) => <option key={s} value={s}>{findingLabels[s]}</option>)}
      </select>
      {status && <input value={note} maxLength={1000} disabled={busy} onChange={(e) => setNote(e.target.value)} placeholder="Ghi chú (vì sao khác AI, cần bổ sung gì…)"
        aria-label={`Ghi chú cho ý ${finding.code}`} />}
      {dirty && <button type="button" className="button button--small button--secondary" disabled={busy} onClick={() => void save()}>{busy ? "Đang lưu…" : "Lưu kết luận"}</button>}
    </div>}
    {error && <Alert message={error} />}
  </li>;
}
