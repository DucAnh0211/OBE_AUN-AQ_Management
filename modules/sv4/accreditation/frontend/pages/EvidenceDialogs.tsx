import { type FormEvent, useEffect, useState } from "react";
import { curriculumApi } from "../../../../common/curriculum/frontend/api";
import type { ProgramVersion } from "../../../../common/curriculum/frontend/types";
import { DialogFrame } from "../../../../../apps/web/src/components/Dialogs";
import { Alert, Dialog, errorInfo, FieldError, LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { Evidence, LmsSource } from "../types";
import { lmsLabels, saveBlob, snapshotSources, useDossier } from "./dossier-ui";

const ACCEPT = ".pdf,.docx,.txt,.md,.jpg,.jpeg,.png,.webp";

// Originals the page can show itself; the rest (DOCX, TXT, MD) are downloaded.
const VIEWABLE: Record<string, string> = { pdf: "application/pdf", jpg: "image/jpeg", jpeg: "image/jpeg", png: "image/png", webp: "image/webp" };
const extensionOf = (fileName: string | null) => fileName?.split(".").pop()?.toLowerCase() ?? "";
export const viewableType = (evidence: Evidence) => evidence.kind === "document" ? VIEWABLE[extensionOf(evidence.fileName)] ?? null : null;
export const isImageEvidence = (evidence: Evidence) => viewableType(evidence)?.startsWith("image/") ?? false;

// A photo or PDF evidence shown in place. The bytes arrive as a download (octet-stream) and are typed here by extension;
// the server accepted an image only if it carried that format's signature.
export function OriginalDialog({ evidence, onClose }: { evidence: Evidence; onClose: () => void }) {
  const { id } = useDossier();
  const [url, setUrl] = useState<string | null>(null);
  const [error, setError] = useState("");
  const type = viewableType(evidence);

  useEffect(() => {
    let created: string | null = null;
    let disposed = false;
    dossierApi.original(id, evidence.id).then((blob) => {
      if (disposed) return;
      created = URL.createObjectURL(new Blob([blob], { type: type ?? "application/octet-stream" }));
      setUrl(created);
    }).catch((caught: unknown) => { if (!disposed) setError(errorInfo(caught).message); });
    return () => { disposed = true; if (created) URL.revokeObjectURL(created); };
  }, [id, evidence.id, type]);

  return <DialogFrame title={evidence.title} description={[evidence.code, evidence.fileName].filter(Boolean).join(" · ")} onClose={onClose} className="dialog--reader">
    {error && <Alert message={error} />}
    {!url ? !error && <LoadingState />
      : type?.startsWith("image/") ? <img className="dossier-image" src={url} alt={evidence.title} />
      : <iframe className="dossier-pdf" title={`Bản gốc ${evidence.fileName ?? evidence.title}`} src={url} />}
    {url && <div className="dialog__actions">
      <button className="button button--secondary" type="button" onClick={() => void dossierApi.original(id, evidence.id)
        .then((b) => saveBlob(b, evidence.fileName ?? evidence.title)).catch((c: unknown) => setError(errorInfo(c).message))}>Tải file</button>
    </div>}
  </DialogFrame>;
}

export function UploadEvidenceDialog({ requirementIds = [], initialCode = "", onClose, onSaved }: {
  requirementIds?: number[];
  // A code the SAR cites: the uploaded file then replaces that code's temporary excerpt.
  initialCode?: string;
  onClose: () => void;
  onSaved: (evidence: Evidence) => void;
}) {
  const { id, report } = useDossier();
  const [file, setFile] = useState<File | null>(null);
  const [title, setTitle] = useState("");
  const [code, setCode] = useState(initialCode);
  const [summary, setSummary] = useState("");
  const [selected, setSelected] = useState<string[]>(requirementIds.map(String));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [fields, setFields] = useState<Record<string, string[]>>({});

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (!file) { setFields({ file: ["Chọn file minh chứng."] }); return; }
    setBusy(true); setError(""); setFields({});
    try {
      onSaved(await dossierApi.uploadEvidence(id, { file, title: title.trim() || file.name, code: code.trim(), summary: summary.trim(),
        requirementIds: selected.map(Number) }));
    } catch (caught) {
      const info = errorInfo(caught);
      setError(info.message); setFields(info.fields);
    } finally { setBusy(false); }
  }

  return (
    <Dialog title="Tải minh chứng" description="Tài liệu thật (PDF, DOCX, TXT, Markdown) hoặc ảnh chụp, bản scan (JPG, PNG, WebP), tối đa 20 MB. Nếu nhập mã mà SAR đã dẫn, tài liệu sẽ thay trích dẫn tạm của mã đó." onClose={onClose}>
      <form className="admin-form dossier-form" onSubmit={submit}>
        {error && <Alert message={error} />}
        <label><span>File</span><input type="file" accept={ACCEPT} onChange={(e) => setFile(e.target.files?.[0] ?? null)} disabled={busy} required />
          <FieldError errors={fields.file} /></label>
        <label><span>Tên minh chứng</span><input value={title} onChange={(e) => setTitle(e.target.value)} maxLength={300} placeholder={file?.name ?? "Ví dụ: Quy chế đánh giá học phần"} disabled={busy} />
          <FieldError errors={fields.title} /></label>
        <label><span>Mã minh chứng (nếu có)</span><input value={code} onChange={(e) => setCode(e.target.value)} maxLength={60} placeholder="Ví dụ: H4.04.02.01" disabled={busy} />
          <FieldError errors={fields.code} /></label>
        <label><span>Tóm tắt</span><textarea value={summary} onChange={(e) => setSummary(e.target.value)} maxLength={4000} disabled={busy} />
          <FieldError errors={fields.summary} /></label>
        <label><span>Gắn với tiêu chí AUN-QA</span>
          <select multiple value={selected} onChange={(e) => setSelected(Array.from(e.target.selectedOptions, (o) => o.value))} disabled={busy}>
            {report.criteria.map((c) => <optgroup key={c.id} label={`Tiêu chuẩn ${c.code}. ${c.title}`}>
              {c.requirements.map((r) => <option key={r.id} value={r.id}>{r.code} · {r.statement.slice(0, 90)}</option>)}
            </optgroup>)}
          </select>
          <FieldError errors={fields.requirementIds} /></label>
        <div className="dialog__actions">
          <button className="button button--ghost" type="button" onClick={onClose} disabled={busy}>Hủy</button>
          <button className="button button--primary" disabled={busy}>{busy ? "Đang tải…" : "Tải lên"}</button>
        </div>
      </form>
    </Dialog>
  );
}

export function GenerateLmsDialog({ onClose, onSaved }: { onClose: () => void; onSaved: (evidence: Evidence) => void }) {
  const { id, report } = useDossier();
  const [versions, setVersions] = useState<ProgramVersion[]>([]);
  const [versionId, setVersionId] = useState("");
  const [source, setSource] = useState<LmsSource>("plo_catalog");
  const [snapshotId, setSnapshotId] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [fields, setFields] = useState<Record<string, string[]>>({});
  const needsSnapshot = snapshotSources.includes(source);

  useEffect(() => {
    let disposed = false;
    curriculumApi.listVersions(report.programId, false).then((items) => {
      if (disposed) return;
      setVersions(items);
      setVersionId((current) => current || String((items.find((v) => v.isCurrent) ?? items[0])?.id ?? ""));
    }).catch((caught: unknown) => { if (!disposed) setError(errorInfo(caught).message); });
    return () => { disposed = true; };
  }, [report.programId]);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setBusy(true); setError(""); setFields({});
    try {
      onSaved(await dossierApi.generateLms(id, { source, versionId: Number(versionId), snapshotId: needsSnapshot ? snapshotId.trim() || null : null }));
    } catch (caught) {
      const info = errorInfo(caught);
      setError(info.message); setFields(info.fields);
    } finally { setBusy(false); }
  }

  return (
    <Dialog title="Sinh minh chứng từ dữ liệu học vụ" description="Đóng băng dữ liệu của một phiên bản CTĐT thành minh chứng kèm mã băm SHA-256. Sinh lại khi dữ liệu thay đổi sẽ thay bản cũ." onClose={onClose}>
      <form className="admin-form" onSubmit={submit}>
        {error && <Alert message={error} />}
        <label><span>Nguồn dữ liệu</span>
          <select value={source} onChange={(e) => setSource(e.target.value as LmsSource)} disabled={busy}>
            {(Object.keys(lmsLabels) as LmsSource[]).map((key) => <option key={key} value={key}>{lmsLabels[key]}</option>)}
          </select><FieldError errors={fields.source} /></label>
        <label><span>Phiên bản CTĐT</span>
          <select value={versionId} onChange={(e) => setVersionId(e.target.value)} disabled={busy} required>
            {versions.length === 0 && <option value="">Chưa có phiên bản</option>}
            {versions.map((v) => <option key={v.id} value={v.id}>{v.versionCode}{v.isCurrent ? " (hiện hành)" : ""}</option>)}
          </select><FieldError errors={fields.versionId} /></label>
        {needsSnapshot && <label><span>Mã snapshot CLO/PLO chính thức</span>
          <input value={snapshotId} onChange={(e) => setSnapshotId(e.target.value)} placeholder="Lấy ở tab Kết quả CLO/PLO của phiên bản" disabled={busy} required />
          <FieldError errors={fields.snapshotId} /></label>}
        <div className="dialog__actions">
          <button className="button button--ghost" type="button" onClick={onClose} disabled={busy}>Hủy</button>
          <button className="button button--primary" disabled={busy || !versionId}>{busy ? "Đang sinh…" : "Sinh minh chứng"}</button>
        </div>
      </form>
    </Dialog>
  );
}

export function PayloadDialog({ evidence, onClose }: { evidence: Evidence; onClose: () => void }) {
  const { id } = useDossier();
  const [payload, setPayload] = useState<string | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let disposed = false;
    dossierApi.payload(id, evidence.id).then((value) => { if (!disposed) setPayload(JSON.stringify(value, null, 2)); })
      .catch((caught: unknown) => { if (!disposed) setError(errorInfo(caught).message); });
    return () => { disposed = true; };
  }, [id, evidence.id]);
  return (
    <Dialog title={evidence.title} description={`SHA-256 ${evidence.sha256 ?? ""}`} onClose={onClose}>
      {error && <Alert message={error} />}
      {payload === null && !error ? <p className="muted-text">Đang tải dữ liệu…</p> : <pre className="dossier-payload">{payload}</pre>}
    </Dialog>
  );
}

// "4.2, 1.1?" – a question mark marks an edge no reviewer has confirmed yet.
export function requirementCodes(evidence: Evidence) {
  return evidence.requirements.map((l) => `${l.requirementCode}${l.confirmed ? "" : "?"}`).join(", ") || "—";
}
