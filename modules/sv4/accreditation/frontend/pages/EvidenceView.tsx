import { type FormEvent, useCallback, useEffect, useMemo, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { useConfirmDialog } from "../../../../../apps/web/src/components/Dialogs";
import { Alert, EmptyState, errorInfo, formatDate, LoadingState, Pagination } from "../../../../../apps/web/src/curriculum/ui";
import { EvidenceIcon } from "../../../../../apps/web/src/accreditation/EvidenceIcon";
import { RowMenu } from "../../../../common/curriculum/frontend/components/RowMenu";
import { dossierApi } from "../api";
import type { DocType, Evidence, EvidenceFilter, EvidenceKind, PagedResult } from "../types";
import { Chip, docTypeLabels, evidenceStatusLabels, KnowledgeChip, lmsLabels, RequirementChips, roundPath, saveBlob, useDossier } from "./dossier-ui";
import { EvidenceAiDialog } from "./EvidenceAiDialog";
import { fileTypeLabels, fileTypeOf, GenerateLmsDialog, UploadEvidenceDialog } from "./EvidenceDialogs";

// The kind filter as the URL spells it: absent = documents and LMS data (temporary SAR excerpts are the to-do list
// of tab "Cần bổ sung", not evidence), "all" = everything.
type KindParam = "" | "all" | EvidenceKind;
const kindChoices: { value: KindParam; label: string; writerOnly?: boolean }[] = [
  { value: "", label: "Tài liệu và dữ liệu" },
  { value: "document", label: "Tài liệu" },
  { value: "lms_data", label: "Dữ liệu học vụ" },
  { value: "sar_excerpt", label: "SAR dẫn, chưa có file", writerOnly: true },
  { value: "all", label: "Tất cả" },
];

// UC20–UC23: the evidence store of one round. Filters live in the URL, so a citation in the SAR can link to a code
// and Back from an evidence page returns to the same list.
export function EvidenceView() {
  const { id, report, canWrite, reload } = useDossier();
  const { confirm, confirmationDialog } = useConfirmDialog();
  const [params, setParams] = useSearchParams();
  const rawKind = params.get("kind") ?? "";
  const kind: KindParam = kindChoices.find((c) => c.value === rawKind)?.value ?? "";
  const filter = useMemo<EvidenceFilter>(() => ({
    q: params.get("q") ?? undefined,
    code: params.get("code") ?? undefined,
    kind: kind === "" ? "real" : kind === "all" ? "" : kind,
    status: canWrite ? params.get("status") ?? undefined : undefined,
    docType: (params.get("docType") ?? "") as DocType | "",
    requirementId: Number(params.get("req")) || undefined,
    page: Number(params.get("page")) || 1,
  }), [params, kind, canWrite]);
  const [draft, setDraft] = useState({ q: filter.q ?? "", code: filter.code ?? "" });
  const [result, setResult] = useState<PagedResult<Evidence> | null>(null);
  const [error, setError] = useState("");
  const [dialog, setDialog] = useState<"upload" | "lms" | { ai: Evidence } | null>(null);

  useEffect(() => { setDraft({ q: filter.q ?? "", code: filter.code ?? "" }); }, [filter.q, filter.code]);

  const load = useCallback(async () => {
    setError("");
    try { setResult(await dossierApi.evidences(id, filter)); }
    catch (caught) { setError(errorInfo(caught).message); }
  }, [id, filter]);

  useEffect(() => { void load(); }, [load]);

  // One filter changed: back to page 1, other filters kept.
  const change = (values: Record<string, string | undefined>) => setParams((current) => {
    const next = new URLSearchParams(current);
    for (const [key, value] of Object.entries(values)) { if (value) next.set(key, value); else next.delete(key); }
    if (!("page" in values)) next.delete("page");
    return next;
  });

  function search(event: FormEvent) {
    event.preventDefault();
    change({ q: draft.q.trim() || undefined, code: draft.code.trim() || undefined });
  }

  async function disable(evidence: Evidence) {
    const accepted = await confirm({ title: "Vô hiệu hóa minh chứng?", description: `"${evidence.title}" không còn được tính trong hồ sơ; lịch sử vẫn được giữ.`,
      confirmLabel: "Vô hiệu hóa", tone: "danger" });
    if (!accepted) return;
    try { await dossierApi.disableEvidence(id, evidence.id); await Promise.all([load(), reload()]); }
    catch (caught) { setError(errorInfo(caught).message); }
  }

  const download = (e: Evidence) => void dossierApi.original(id, e.id).then((b) => saveBlob(b, e.fileName ?? e.title)).catch((c: unknown) => setError(errorInfo(c).message));
  const saved = () => { setDialog(null); void Promise.all([load(), reload()]); };
  const filtered = !!(filter.q || filter.code || filter.docType || filter.requirementId || kind || filter.status);

  return <>
    {canWrite && <div className="dossier-actions">
      <button className="button button--primary" onClick={() => setDialog("upload")}>Tải minh chứng</button>
      <button className="button button--secondary" onClick={() => setDialog("lms")}>Sinh từ dữ liệu học vụ</button>
    </div>}
    <form className="dossier-filters dossier-filters--evidence" onSubmit={search} role="search">
      <label className="dossier-filters__wide">Từ khóa<input type="search" value={draft.q} onChange={(e) => setDraft({ ...draft, q: e.target.value })} maxLength={200} placeholder="Tên, tóm tắt, trích dẫn" /></label>
      <label>Mã<input value={draft.code} onChange={(e) => setDraft({ ...draft, code: e.target.value })} maxLength={60} placeholder="H4.04.02.01" /></label>
      <label>Tiêu chí<select value={filter.requirementId ?? ""} onChange={(e) => change({ req: e.target.value || undefined })}>
        <option value="">Mọi tiêu chí</option>
        {report.criteria.map((c) => <optgroup key={c.id} label={`Tiêu chuẩn ${c.code}. ${c.title}`}>
          {c.requirements.map((r) => <option key={r.id} value={r.id}>{r.code} · {r.statement.slice(0, 70)}</option>)}
        </optgroup>)}
      </select></label>
      <label>Loại tài liệu<select value={filter.docType ?? ""} onChange={(e) => change({ docType: e.target.value || undefined })}>
        <option value="">Mọi loại</option>
        {(Object.keys(docTypeLabels) as DocType[]).map((k) => <option key={k} value={k}>{docTypeLabels[k]}</option>)}
      </select></label>
      {canWrite && <label>Trạng thái<select value={filter.status ?? ""} onChange={(e) => change({ status: e.target.value || undefined })}>
        <option value="">Còn hiệu lực</option>
        <option value="all">Tất cả, kể cả lịch sử</option>
        <option value="superseded">Đã thay thế</option>
        <option value="disabled">Vô hiệu hóa</option>
      </select></label>}
      <button className="button button--secondary">Tìm</button>
    </form>
    <div className="dossier-filters__row">
      <div className="dossier-segments" role="group" aria-label="Loại minh chứng">
        {kindChoices.filter((c) => canWrite || !c.writerOnly).map((c) => <button key={c.value} type="button" aria-pressed={kind === c.value}
          onClick={() => change({ kind: c.value || undefined })}>{c.label}</button>)}
      </div>
      {filtered && <button type="button" className="link-button" onClick={() => setParams(new URLSearchParams())}>Xóa bộ lọc</button>}
    </div>
    {kind === "" && report.summary.excerpts > 0 && <p className="dossier-note">
      SAR còn dẫn {report.summary.excerpts} mã minh chứng chưa có file. <Link to={`${roundPath(id)}/missing`}>Xem danh sách cần bổ sung</Link>.
    </p>}
    {error && <Alert message={error} onRetry={() => void load()} />}
    {result === null ? <LoadingState /> : result.items.length === 0 ? <EmptyState>Không có minh chứng phù hợp.</EmptyState> : <>
      <ul className="dossier-evlist">{result.items.map((e) => {
        const type = fileTypeOf(e);
        const summary = e.summary ?? e.aiSummary;
        const docType = e.docType ?? e.aiDocType;
        const live = e.status === "active" || e.status === "temporary";
        return <li key={e.id} className="dossier-evlist__item">
          <EvidenceIcon type={type} />
          <div className="dossier-evlist__body">
            <div className="dossier-evlist__title">
              {e.code && <span className="dossier-evlist__code">{e.code}</span>}
              <Link to={`${roundPath(id)}/evidence/${e.id}`}>{e.title}</Link>
            </div>
            <div className="dossier-evlist__meta">
              <span>{e.lmsSource ? lmsLabels[e.lmsSource] : fileTypeLabels[type]}</span>
              {docType && <span className="dossier-tag" title={e.docType ? "Loại do người duyệt chọn" : "Loại AI đề xuất, chưa được chọn"}>
                {docTypeLabels[docType]}{e.docType ? "" : " (AI)"}</span>}
              {!live && <Chip kind="ev" value={e.status} label={evidenceStatusLabels[e.status]} />}
              {canWrite && e.knowledgeStatus && <KnowledgeChip status={e.knowledgeStatus} />}
              <span>Cập nhật {formatDate(e.updatedAt)}</span>
            </div>
            {summary && <p className="dossier-evlist__summary">{!e.summary && <span className="dossier-tag">AI tóm tắt</span>} {summary}</p>}
            {e.excerptText && <p className="dossier-evlist__summary">“{e.excerptText}”{e.locator ? ` – ${e.locator}` : ""}</p>}
            <div className="dossier-evlist__reqs"><span className="muted-text">Tiêu chí:</span> <RequirementChips links={e.requirements} empty="chưa gắn" /></div>
          </div>
          <div className="dossier-evlist__actions">
            <Link className="button button--small button--secondary" to={`${roundPath(id)}/evidence/${e.id}`}>Xem</Link>
            {e.kind === "document" && <button type="button" className="button button--small button--ghost" onClick={() => download(e)}>Tải về</button>}
            {canWrite && <RowMenu label={`Thao tác khác cho ${e.title}`} items={[
              ...(e.kind === "document" ? [{ label: e.aiStatus === "done" ? "Trợ lý AI (đã phân tích)" : "Trợ lý AI", onSelect: () => setDialog({ ai: e }) }] : []),
              ...(live ? [{ label: "Vô hiệu hóa", onSelect: () => void disable(e) }] : []),
            ]} />}
          </div>
        </li>;
      })}</ul>
      <Pagination page={result.page} totalPages={result.totalPages} totalItems={result.totalItems} onChange={(page) => change({ page: String(page) })} />
    </>}
    {confirmationDialog}
    {dialog === "upload" && <UploadEvidenceDialog onClose={() => setDialog(null)} onSaved={saved} />}
    {dialog === "lms" && <GenerateLmsDialog onClose={() => setDialog(null)} onSaved={saved} />}
    {dialog && typeof dialog === "object" && <EvidenceAiDialog evidence={dialog.ai} onClose={() => setDialog(null)}
      onChanged={() => void Promise.all([load(), reload()])} />}
  </>;
}
