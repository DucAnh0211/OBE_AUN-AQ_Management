import { type FormEvent, useCallback, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { useConfirmDialog } from "../../../../../apps/web/src/components/Dialogs";
import { Alert, EmptyState, errorInfo, formatDate, LoadingState, Pagination } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { DocType, Evidence, EvidenceFilter, EvidenceKind, PagedResult } from "../types";
import { Chip, docTypeLabels, evidenceStatusLabels, KindChip, kindLabels, KnowledgeChip, lmsLabels, saveBlob, useDossier } from "./dossier-ui";
import { EvidenceAiDialog } from "./EvidenceAiDialog";
import { GenerateLmsDialog, isImageEvidence, OriginalDialog, PayloadDialog, requirementCodes, UploadEvidenceDialog, viewableType } from "./EvidenceDialogs";

// UC20–UC23: the evidence store of one round, searchable by text, kind, status and code.
export function EvidenceView() {
  const { id, report, canWrite, reload } = useDossier();
  const { confirm, confirmationDialog } = useConfirmDialog();
  // Temporary SAR excerpts are a to-do list (tab "Cần bổ sung"), not evidence: hidden here unless asked for.
  const [filter, setFilter] = useState<EvidenceFilter>({ page: 1, kind: "real" });
  const [draft, setDraft] = useState({ q: "", code: "" });
  const [result, setResult] = useState<PagedResult<Evidence> | null>(null);
  const [error, setError] = useState("");
  const [dialog, setDialog] = useState<"upload" | "lms" | { payload: Evidence } | { original: Evidence } | { ai: Evidence } | null>(null);

  const load = useCallback(async () => {
    setError("");
    try { setResult(await dossierApi.evidences(id, filter)); }
    catch (caught) { setError(errorInfo(caught).message); }
  }, [id, filter]);

  useEffect(() => { void load(); }, [load]);

  function search(event: FormEvent) {
    event.preventDefault();
    setFilter((current) => ({ ...current, q: draft.q.trim() || undefined, code: draft.code.trim() || undefined, page: 1 }));
  }

  async function disable(evidence: Evidence) {
    const accepted = await confirm({ title: "Vô hiệu hóa minh chứng?", description: `"${evidence.title}" không còn được tính trong hồ sơ; lịch sử vẫn được giữ.`,
      confirmLabel: "Vô hiệu hóa", tone: "danger" });
    if (!accepted) return;
    try { await dossierApi.disableEvidence(id, evidence.id); await Promise.all([load(), reload()]); }
    catch (caught) { setError(errorInfo(caught).message); }
  }

  const saved = () => { setDialog(null); void Promise.all([load(), reload()]); };

  return <>
    {canWrite && <div className="dossier-actions">
      <button className="button button--primary" onClick={() => setDialog("upload")}>Tải minh chứng</button>
      <button className="button button--secondary" onClick={() => setDialog("lms")}>Sinh từ dữ liệu học vụ</button>
    </div>}
    <form className="dossier-filters" onSubmit={search}>
      <label>Từ khóa<input value={draft.q} onChange={(e) => setDraft({ ...draft, q: e.target.value })} maxLength={200} placeholder="Tên, mã, tóm tắt, trích dẫn" /></label>
      <label>Mã<input value={draft.code} onChange={(e) => setDraft({ ...draft, code: e.target.value })} maxLength={60} placeholder="H4.04.02.01" /></label>
      <label>Loại<select value={filter.kind ?? ""} onChange={(e) => setFilter({ ...filter, kind: e.target.value as EvidenceKind | "real" | "", page: 1 })}>
        <option value="real">Tài liệu và dữ liệu học vụ</option>
        <option value="">Tất cả, kể cả trích dẫn SAR</option>
        {(Object.keys(kindLabels) as EvidenceKind[]).map((k) => <option key={k} value={k}>{kindLabels[k]}</option>)}
      </select></label>
      <label>Trạng thái<select value={filter.status ?? ""} onChange={(e) => setFilter({ ...filter, status: e.target.value || undefined, page: 1 })}>
        <option value="">Còn hiệu lực</option>
        <option value="all">Tất cả, kể cả lịch sử</option>
        <option value="superseded">Đã thay thế</option>
        <option value="disabled">Vô hiệu hóa</option>
      </select></label>
      <label>Loại tài liệu<select value={filter.docType ?? ""} onChange={(e) => setFilter({ ...filter, docType: e.target.value as DocType | "", page: 1 })}>
        <option value="">Mọi loại</option>
        {(Object.keys(docTypeLabels) as DocType[]).map((k) => <option key={k} value={k}>{docTypeLabels[k]}</option>)}
      </select></label>
      <button className="button button--secondary">Tìm</button>
    </form>
    {filter.kind === "real" && report.summary.excerpts > 0 && <p className="dossier-note">
      Đang ẩn {report.summary.excerpts} mã SAR có dẫn nhưng chưa có file. <Link to={`/accreditation/rounds/${id}/missing`}>Xem danh sách cần bổ sung</Link>.
    </p>}
    {error && <Alert message={error} onRetry={() => void load()} />}
    {result === null ? <LoadingState /> : result.items.length === 0 ? <EmptyState>Không có minh chứng phù hợp.</EmptyState> : <>
      <div className="data-table-wrap"><table className="data-table">
        <thead><tr><th>Mã</th><th>Minh chứng</th><th>Loại</th><th>Trạng thái</th><th>Tiêu chí</th><th>Cập nhật</th><th className="align-right">Thao tác</th></tr></thead>
        <tbody>{result.items.map((e) => <tr key={e.id}>
          <td>{e.code ?? "—"}</td>
          <td>{e.title}{isImageEvidence(e) && <span className="dossier-tag dossier-figures">Ảnh</span>}
            {(e.docType ?? e.aiDocType) && <span className="dossier-tag" title={e.docType ? "Loại do người duyệt chọn" : "Loại AI đề xuất, chưa được chọn"}>
              {docTypeLabels[(e.docType ?? e.aiDocType)!]}{e.docType ? "" : " (AI)"}</span>}
            {(e.summary ?? e.aiSummary) && <><br /><small className="muted-text">{(e.summary ?? e.aiSummary)!.slice(0, 180)}{e.summary ? "" : " (AI)"}</small></>}
            {e.lmsSource && <><br /><small className="muted-text">{lmsLabels[e.lmsSource]}</small></>}
            {e.excerptText && <><br /><small className="muted-text">“{e.excerptText.slice(0, 160)}”{e.locator ? ` – ${e.locator}` : ""}</small></>}</td>
          <td><KindChip kind={e.kind} /></td>
          <td><Chip kind="ev" value={e.status} label={evidenceStatusLabels[e.status]} />{e.knowledgeStatus && <><br /><KnowledgeChip status={e.knowledgeStatus} /></>}</td>
          <td title="Dấu ? là liên kết chưa được xác nhận">{requirementCodes(e)}</td>
          <td>{formatDate(e.updatedAt)}</td>
          <td><div className="table-actions">
            {viewableType(e) && <button className="button button--small button--secondary" onClick={() => setDialog({ original: e })}>Xem</button>}
            {e.kind === "document" && <button className="button button--small" onClick={() => void dossierApi.original(id, e.id).then((b) => saveBlob(b, e.fileName ?? e.title)).catch((c: unknown) => setError(errorInfo(c).message))}>Tải file</button>}
            {e.kind === "lms_data" && <button className="button button--small" onClick={() => setDialog({ payload: e })}>Xem dữ liệu</button>}
            {e.kind === "document" && <button className="button button--small" onClick={() => setDialog({ ai: e })}
              title="Tóm tắt, loại tài liệu và tiêu chí AI đề xuất">{e.aiStatus === "done" ? "AI ✓" : "AI"}</button>}
            {canWrite && (e.status === "active" || e.status === "temporary") && <button className="button button--small button--danger" onClick={() => void disable(e)}>Vô hiệu hóa</button>}
          </div></td>
        </tr>)}</tbody>
      </table></div>
      <Pagination page={result.page} totalPages={result.totalPages} totalItems={result.totalItems} onChange={(page) => setFilter({ ...filter, page })} />
    </>}
    {confirmationDialog}
    {dialog === "upload" && <UploadEvidenceDialog onClose={() => setDialog(null)} onSaved={saved} />}
    {dialog === "lms" && <GenerateLmsDialog onClose={() => setDialog(null)} onSaved={saved} />}
    {dialog && typeof dialog === "object" && "payload" in dialog && <PayloadDialog evidence={dialog.payload} onClose={() => setDialog(null)} />}
    {dialog && typeof dialog === "object" && "original" in dialog && <OriginalDialog evidence={dialog.original} onClose={() => setDialog(null)} />}
    {dialog && typeof dialog === "object" && "ai" in dialog && <EvidenceAiDialog evidence={dialog.ai} onClose={() => setDialog(null)}
      onChanged={() => void Promise.all([load(), reload()])} />}
  </>;
}
