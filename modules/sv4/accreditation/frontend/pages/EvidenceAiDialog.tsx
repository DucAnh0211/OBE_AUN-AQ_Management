import { type FormEvent, useState } from "react";
import { Alert, Dialog, errorInfo, FieldError, formatDate } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { DocType, Evidence } from "../types";
import { docTypeLabels, useDossier } from "./dossier-ui";

const isLive = (e: Evidence) => e.status === "active" || e.status === "temporary";

// AI Evidence Assistant on one document: the model reads it and proposes a summary, a document type and the requirements
// it may support. Nothing it says counts until a person takes it over: the summary and type are copied into the record's
// own fields on request, and each proposed requirement link waits for "Xác nhận".
export function EvidenceAiDialog({ evidence, onClose, onChanged }: { evidence: Evidence; onClose: () => void; onChanged: () => void }) {
  const { id, canWrite } = useDossier();
  const [current, setCurrent] = useState(evidence);
  const [summary, setSummary] = useState(evidence.summary ?? "");
  const [docType, setDocType] = useState<DocType | "">(evidence.docType ?? "");
  const [busy, setBusy] = useState<"" | "analyze" | "save" | "link">("");
  const [error, setError] = useState("");
  const [fields, setFields] = useState<Record<string, string[]>>({});
  const writable = canWrite && isLive(current);
  const proposals = current.requirements.filter((l) => l.source === "llm" && !l.confirmed);

  async function run(kind: "analyze" | "save" | "link", action: () => Promise<Evidence>) {
    setBusy(kind); setError(""); setFields({});
    try { setCurrent(await action()); onChanged(); }
    catch (caught) { const info = errorInfo(caught); setError(info.message); setFields(info.fields); }
    finally { setBusy(""); }
  }

  function save(event: FormEvent) {
    event.preventDefault();
    void run("save", () => dossierApi.updateEvidence(id, current.id, { title: current.title, code: current.code, summary: summary.trim() || null, docType }));
  }

  return <Dialog title={`Trợ lý AI · ${current.title}`} description={[current.code, current.fileName].filter(Boolean).join(" · ")} onClose={onClose}>
    {error && <Alert message={error} />}
    <section className="dossier-ai-box" aria-live="polite">
      <div className="dossier-ai-box__head">
        <strong>AI đọc tài liệu</strong>
        {current.aiStatus === "done" && <span className="muted-text">{current.aiModel} · {current.aiAnalyzedAt ? formatDate(current.aiAnalyzedAt) : ""}</span>}
        {writable && current.kind === "document" && <button type="button" className="button button--small button--secondary" disabled={!!busy}
          onClick={() => void run("analyze", () => dossierApi.analyzeEvidence(id, current.id))}>
          {busy === "analyze" ? "AI đang đọc…" : current.aiStatus === "done" ? "Phân tích lại" : "AI tóm tắt & phân loại"}</button>}
      </div>
      {current.aiStatus === null && <p className="muted-text">Chưa phân tích. AI đọc tối đa khoảng 30.000 ký tự đầu của tài liệu; cần LLM_API_KEY trên AI service.</p>}
      {current.aiError && <p className="dossier-note">{current.aiError}</p>}
      {current.aiStatus === "done" && <>
        <p className="dossier-ai-box__summary">{current.aiSummary}</p>
        <p>Loại tài liệu AI đề xuất: <span className="dossier-tag">{current.aiDocType ? docTypeLabels[current.aiDocType] : "—"}</span></p>
        {writable && <button type="button" className="button button--small button--ghost" disabled={!!busy}
          onClick={() => { setSummary(current.aiSummary ?? summary); setDocType(current.aiDocType ?? docType); }}>Dùng tóm tắt và loại tài liệu của AI</button>}
      </>}
      {proposals.length > 0 && <>
        <h3>Tiêu chí AI đề xuất (chờ xác nhận)</h3>
        <ul className="dossier-ev-list">{proposals.map((l) => <li key={l.requirementId} className="dossier-ev-item">
          <span className="dossier-ev-mark" aria-hidden="true">○</span>
          <div><strong>{l.requirementCode}</strong>{l.reason && <div className="dossier-ev-item__meta">{l.reason}</div>}
            {writable && <div className="dossier-ev-item__actions">
              <button type="button" className="link-button" disabled={!!busy}
                onClick={() => void run("link", () => dossierApi.confirmRequirement(id, current.id, l.requirementId))}>Xác nhận</button>
              <button type="button" className="link-button" disabled={!!busy}
                onClick={() => void run("link", () => dossierApi.unlinkRequirement(id, current.id, l.requirementId))}>Bỏ</button>
            </div>}</div>
        </li>)}</ul>
      </>}
      <p className="muted-text">Kết quả AI chỉ là đề xuất: không tự thay tóm tắt chính thức, không tự tính vào hồ sơ khi chưa xác nhận.</p>
    </section>
    <form className="admin-form dossier-form" onSubmit={save}>
      <label><span>Loại tài liệu</span>
        <select value={docType} onChange={(e) => setDocType(e.target.value as DocType | "")} disabled={!writable || !!busy}>
          <option value="">Chưa phân loại</option>
          {(Object.keys(docTypeLabels) as DocType[]).map((k) => <option key={k} value={k}>{docTypeLabels[k]}</option>)}
        </select><FieldError errors={fields.docType} /></label>
      <label><span>Tóm tắt chính thức</span><textarea value={summary} onChange={(e) => setSummary(e.target.value)} maxLength={4000} disabled={!writable || !!busy} />
        <FieldError errors={fields.summary} /></label>
      <div className="dialog__actions">
        <button className="button button--ghost" type="button" onClick={onClose}>Đóng</button>
        {writable && <button className="button button--primary" disabled={!!busy}>{busy === "save" ? "Đang lưu…" : "Lưu"}</button>}
      </div>
    </form>
  </Dialog>;
}
