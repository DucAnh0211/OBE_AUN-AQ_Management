import { lazy, Suspense, useCallback, useEffect, useState } from "react";
import { Link, useLocation, useNavigate, useParams } from "react-router-dom";
import { useConfirmDialog } from "../../../../../apps/web/src/components/Dialogs";
import { Alert, EmptyState, errorInfo, formatDate, LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { EvidenceIcon } from "../../../../../apps/web/src/accreditation/EvidenceIcon";
import { dossierApi } from "../api";
import type { Evidence } from "../types";
import { Chip, docTypeLabels, evidenceStatusLabels, lmsLabels, readerPath, RequirementChips, roundPath, saveBlob, useDossier } from "./dossier-ui";
import { EvidenceAiDialog } from "./EvidenceAiDialog";
import { extensionOf, fileTypeLabels, fileTypeOf, imageType } from "./EvidenceDialogs";
import { LmsPayloadView } from "./LmsPayloadView";

const PdfPane = lazy(() => import("../../../../../apps/web/src/accreditation/PdfPane"));
const EvidenceText = lazy(() => import("../../../../../apps/web/src/accreditation/EvidenceText"));
const DocxPreview = lazy(() => import("../../../../../apps/web/src/accreditation/DocxPreview"));

type Content =
  | { kind: "pdf" | "image"; url: string }
  | { kind: "text"; text: string; markdown: boolean }
  | { kind: "docx"; data: ArrayBuffer }
  | { kind: "data"; payload: unknown }
  | { kind: "none" };

// One piece of evidence on a page of its own: the file (or the frozen data) on the left, what it is and what it
// supports on the right. Reached from the evidence store, a requirement or a SAR citation; Back returns there.
export function EvidenceViewerPage() {
  const { id, canWrite, reload } = useDossier();
  const evidenceId = Number(useParams().evidenceId);
  const navigate = useNavigate();
  const location = useLocation();
  const { confirm, confirmationDialog } = useConfirmDialog();
  const [evidence, setEvidence] = useState<Evidence | null>(null);
  const [content, setContent] = useState<Content | null>(null);
  const [zoomed, setZoomed] = useState(false);
  const [assistant, setAssistant] = useState(false);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    setError("");
    try { setEvidence(await dossierApi.evidence(id, evidenceId)); }
    catch (caught) { setError(errorInfo(caught).message); }
  }, [id, evidenceId]);
  useEffect(() => { setEvidence(null); void load(); }, [load]);

  // What the page draws, by the kind of file; fetched again only when the file changes, not when the record is edited.
  // Object URLs are let go when the page closes.
  const type = evidence ? fileTypeOf(evidence) : null;
  const shownId = evidence?.id ?? null;
  const fileName = evidence?.fileName ?? null;
  const mime = type === "pdf" ? "application/pdf" : evidence ? imageType(evidence) : null;
  useEffect(() => {
    if (shownId === null || !type) return;
    let disposed = false;
    let created: string | null = null;
    setContent(null);
    const show = (value: Content) => { if (!disposed) setContent(value); };
    const failed = (caught: unknown) => { if (!disposed) { setError(errorInfo(caught).message); setContent({ kind: "none" }); } };
    if (type === "data") dossierApi.payload(id, shownId).then((payload) => show({ kind: "data", payload })).catch(failed);
    else if (type === "pdf" || type === "image") {
      dossierApi.original(id, shownId).then((blob) => {
        created = URL.createObjectURL(new Blob([blob], { type: mime ?? "application/octet-stream" }));
        if (disposed) URL.revokeObjectURL(created); else show({ kind: type, url: created });
      }).catch(failed);
    } else if (type === "text") {
      dossierApi.original(id, shownId).then((blob) => blob.text())
        .then((text) => show({ kind: "text", text, markdown: extensionOf(fileName) === "md" })).catch(failed);
    } else if (type === "docx") {
      dossierApi.original(id, shownId).then((blob) => blob.arrayBuffer()).then((data) => show({ kind: "docx", data })).catch(failed);
    } else show({ kind: "none" });
    return () => { disposed = true; if (created) URL.revokeObjectURL(created); };
  }, [id, shownId, type, mime, fileName]);

  // Back to wherever the reader came from (the store keeps its filters in the URL), else the store itself.
  const back = () => { if (location.key !== "default") navigate(-1); else navigate(`${roundPath(id)}/evidence`); };
  function download() {
    if (!evidence) return;
    void dossierApi.original(id, evidence.id).then((b) => saveBlob(b, evidence.fileName ?? evidence.title)).catch((c: unknown) => setError(errorInfo(c).message));
  }

  async function disable() {
    if (!evidence) return;
    const accepted = await confirm({ title: "Vô hiệu hóa minh chứng?", description: `"${evidence.title}" không còn được tính trong hồ sơ; lịch sử vẫn được giữ.`,
      confirmLabel: "Vô hiệu hóa", tone: "danger" });
    if (!accepted) return;
    try { await dossierApi.disableEvidence(id, evidence.id); await Promise.all([load(), reload()]); }
    catch (caught) { setError(errorInfo(caught).message); }
  }

  if (!Number.isInteger(evidenceId) || evidenceId < 1) return <Alert message="Mã minh chứng không hợp lệ." />;
  if (!evidence) return error ? <Alert message={error} onRetry={() => void load()} /> : <LoadingState />;

  const live = evidence.status === "active" || evidence.status === "temporary";
  const summary = evidence.summary ?? evidence.aiSummary;
  const docType = evidence.docType ?? evidence.aiDocType;
  const isFile = evidence.kind === "document";

  return <div className="dossier-viewer">
    <div className="dossier-viewer__top">
      <button type="button" className="link-button" onClick={back}>← Quay lại</button>
      <Link to={`${roundPath(id)}/evidence`}>Kho minh chứng</Link>
    </div>
    <header className="dossier-viewer__head">
      <EvidenceIcon type={type ?? "file"} size={30} />
      <div>
        <h2>{evidence.title}</h2>
        <p className="muted-text">{[evidence.code, type ? fileTypeLabels[type] : null, evidence.fileName, `cập nhật ${formatDate(evidence.updatedAt)}`].filter(Boolean).join(" · ")}
          {!live && <> · <Chip kind="ev" value={evidence.status} label={evidenceStatusLabels[evidence.status]} /></>}</p>
      </div>
      <div className="dossier-actions dossier-actions--tight">
        {isFile && <button type="button" className="button button--secondary" onClick={download}>Tải về</button>}
        {canWrite && isFile && <button type="button" className="button button--ghost" onClick={() => setAssistant(true)}>Trợ lý AI</button>}
        {canWrite && live && <button type="button" className="button button--danger" onClick={() => void disable()}>Vô hiệu hóa</button>}
      </div>
    </header>
    {error && <Alert message={error} />}

    <div className="dossier-viewer__body">
      <section className="dossier-viewer__content" aria-label="Nội dung minh chứng">
        {evidence.kind === "sar_excerpt" ? <div className="dossier-viewer__excerpt">
          <p>SAR dẫn mã <strong>{evidence.code ?? evidence.title}</strong> nhưng kho chưa có tài liệu cho mã này.</p>
          {evidence.excerptText && <blockquote>“{evidence.excerptText}”</blockquote>}
          {evidence.locator && <p className="muted-text">Vị trí trong SAR: {evidence.locator}</p>}
          {evidence.requirements[0] && <Link className="button button--small button--secondary" to={readerPath(id, { req: evidence.requirements[0].requirementId })}>Đọc đoạn này trong SAR</Link>}
        </div>
          : content === null ? <LoadingState />
          : content.kind === "data" ? <LmsPayloadView payload={content.payload} />
          : content.kind === "pdf" ? <Suspense fallback={<LoadingState />}><PdfPane url={content.url} page={1} /></Suspense>
          : content.kind === "image" ? <button type="button" className={`dossier-viewer__image${zoomed ? " dossier-viewer__image--zoomed" : ""}`}
              onClick={() => setZoomed(!zoomed)} title={zoomed ? "Thu nhỏ vừa khung" : "Xem cỡ thật"}>
              <img src={content.url} alt={evidence.title} /></button>
          : content.kind === "text" ? <Suspense fallback={<LoadingState />}><EvidenceText text={content.text} markdown={content.markdown} /></Suspense>
          : content.kind === "docx" ? <Suspense fallback={<LoadingState />}><DocxPreview data={content.data} title={evidence.title} /></Suspense>
          : <EmptyState>
            <strong>Không xem trước được tệp {extensionOf(evidence.fileName).toUpperCase() || "này"}</strong>
            <span>Tải về để mở bằng phần mềm trên máy.</span>
            {isFile && <button type="button" className="button button--small button--secondary" onClick={download}>Tải về</button>}
          </EmptyState>}
      </section>

      <aside className="dossier-viewer__side" aria-label="Thông tin minh chứng">
        <section>
          <h3>Tóm tắt{!evidence.summary && evidence.aiSummary ? <span className="dossier-tag">AI tóm tắt</span> : null}</h3>
          {summary ? <p>{summary}</p> : <p className="muted-text">Chưa có tóm tắt.</p>}
        </section>
        <section>
          <h3>Loại tài liệu</h3>
          <p>{evidence.lmsSource ? lmsLabels[evidence.lmsSource] : docType ? docTypeLabels[docType] : "Chưa phân loại"}
            {!evidence.docType && evidence.aiDocType && !evidence.lmsSource ? <span className="dossier-tag">AI đề xuất</span> : null}</p>
        </section>
        <section>
          <h3>Tiêu chí liên quan</h3>
          <RequirementChips links={evidence.requirements} empty="Chưa gắn tiêu chí nào." />
          {evidence.requirements.some((l) => !l.confirmed) && <p className="muted-text">Chip viền đứt: liên kết chưa được người duyệt xác nhận.</p>}
        </section>
        {evidence.claims.length > 0 && <section>
          <h3>SAR dẫn tới</h3>
          <p>{evidence.claims.length} nhận định trong SAR dựa vào minh chứng này.</p>
        </section>}
        {evidence.supersededById && <section>
          <h3>Đã có bản mới</h3>
          <Link to={`${roundPath(id)}/evidence/${evidence.supersededById}`}>Mở bản thay thế →</Link>
        </section>}
        {(evidence.sha256 || evidence.capturedAt) && <details className="dossier-viewer__proof">
          <summary>Thông tin kiểm chứng</summary>
          {evidence.capturedAt && <p>Đóng băng lúc {formatDate(evidence.capturedAt)}</p>}
          {evidence.sha256 && <p>SHA-256: <code>{evidence.sha256}</code></p>}
        </details>}
      </aside>
    </div>
    {assistant && <EvidenceAiDialog evidence={evidence} onClose={() => setAssistant(false)} onChanged={() => void Promise.all([load(), reload()])} />}
    {confirmationDialog}
  </div>;
}
