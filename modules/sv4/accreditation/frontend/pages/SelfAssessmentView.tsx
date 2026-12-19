import { type FormEvent, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { curriculumApi } from "../../../../common/curriculum/frontend/api";
import type { ProgramVersion } from "../../../../common/curriculum/frontend/types";
import { useConfirmDialog } from "../../../../../apps/web/src/components/Dialogs";
import { Alert, Dialog, EmptyState, errorInfo, FieldError, formatDate, LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type {
  ReportContent, ReportFact, ReportSectionStatus, ReportSource, ReportStatement, SelfAssessmentReport, SelfAssessmentSection, SelfAssessmentSummary,
} from "../types";
import { Chip, roundPath, saveBlob, useDossier } from "./dossier-ui";

// The AUN-QA v4.0 rating scale.
export const ratingLabels: Record<number, string> = {
  1: "Hoàn toàn không đáp ứng",
  2: "Không đáp ứng, cần cải tiến nhiều",
  3: "Chưa đáp ứng, cải tiến nhỏ sẽ đáp ứng",
  4: "Đáp ứng đúng yêu cầu",
  5: "Tốt hơn yêu cầu",
  6: "Ví dụ về thực tiễn tốt",
  7: "Xuất sắc (đẳng cấp thế giới)",
};
const sectionLabels: Record<ReportSectionStatus, string> = {
  pending: "Chưa soạn", generated: "AI đã soạn", failed: "Soạn lỗi", edited: "Đã chỉnh sửa", approved: "Đã duyệt",
};
const sectionChip: Record<ReportSectionStatus, string> = { pending: "empty", generated: "data_only", failed: "empty", edited: "sar_only", approved: "covered" };
const parts = [
  ["situation", "Hiện trạng"], ["strengths", "Điểm mạnh"], ["weaknesses", "Tồn tại"], ["improvements", "Kế hoạch cải tiến"],
] as const;
type Part = typeof parts[number][0];

const reportPath = (id: number, reportId?: number) => `${roundPath(id)}/ai-report${reportId ? `/${reportId}` : ""}`;
const format = (items: ReportStatement[]) => items.map((s) => s.text + s.refs.map((r) => ` [${r}]`).join("")).join("\n");

// --- List of the round's reports, and a new one.
export function SelfAssessmentList() {
  const { id, canWrite } = useDossier();
  const navigate = useNavigate();
  const [items, setItems] = useState<SelfAssessmentSummary[] | null>(null);
  const [error, setError] = useState("");
  const [creating, setCreating] = useState(false);

  const load = useCallback(async () => {
    try { setItems(await dossierApi.reports(id)); setError(""); }
    catch (caught) { setError(errorInfo(caught).message); }
  }, [id]);
  useEffect(() => { void load(); }, [load]);

  return <>
    <p className="dossier-note">
      AI soạn dự thảo báo cáo tự đánh giá theo từng tiêu chuẩn AUN-QA (hiện trạng, điểm mạnh, tồn tại, kế hoạch cải tiến và mức gợi ý 1–7)
      chỉ từ minh chứng trong kho và số liệu CLO/PLO hệ thống tính được. Mỗi nhận định dẫn nguồn; nhận định không có nguồn được đánh dấu
      “thiếu minh chứng”. Người phụ trách chỉnh sửa, xác nhận mức đánh giá và duyệt từng tiêu chuẩn trước khi phê duyệt cả báo cáo.
    </p>
    {canWrite && <div className="dossier-actions"><button className="button button--primary" onClick={() => setCreating(true)}>Tạo báo cáo mới</button></div>}
    {error && <Alert message={error} onRetry={() => void load()} />}
    {items === null ? !error && <LoadingState /> : items.length === 0
      ? <EmptyState>Chưa có báo cáo AI nào cho đợt kiểm định này.{canWrite ? " Bấm “Tạo báo cáo mới” để bắt đầu." : ""}</EmptyState>
      : <div className="data-table-wrap"><table className="data-table">
        <thead><tr><th>Báo cáo</th><th>Trạng thái</th><th className="align-right">Đã soạn</th><th className="align-right">Đã duyệt</th><th>Tạo lúc</th></tr></thead>
        <tbody>{items.map((r) => <tr key={r.id}>
          <td><Link to={reportPath(id, r.id)}>{r.title}</Link>{r.evidenceId && <small className="muted-text"> · đã lưu vào kho minh chứng</small>}</td>
          <td><Chip kind="gap" value={r.status === "approved" ? "covered" : "sar_only"} label={r.status === "approved" ? "Đã phê duyệt" : "Bản nháp"} /></td>
          <td className="align-right">{r.drafted}/{r.sections}</td>
          <td className="align-right">{r.approved}/{r.sections}</td>
          <td>{formatDate(r.createdAt)}</td>
        </tr>)}</tbody>
      </table></div>}
    {creating && <CreateReportDialog onClose={() => setCreating(false)} onSaved={(created) => navigate(reportPath(id, created.id))} />}
  </>;
}

function CreateReportDialog({ onClose, onSaved }: { onClose: () => void; onSaved: (report: SelfAssessmentReport) => void }) {
  const { id, report } = useDossier();
  const [versions, setVersions] = useState<ProgramVersion[]>([]);
  const [versionId, setVersionId] = useState("");
  const [title, setTitle] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [fields, setFields] = useState<Record<string, string[]>>({});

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
    try { onSaved(await dossierApi.createReport(id, { versionId: versionId ? Number(versionId) : null, title: title.trim() || null })); }
    catch (caught) { const info = errorInfo(caught); setError(info.message); setFields(info.fields); }
    finally { setBusy(false); }
  }

  return <Dialog title="Tạo báo cáo tự đánh giá bằng AI"
    description="Hệ thống chụp lại số liệu của phiên bản CTĐT (PLO, CLO, độ phủ đánh giá, snapshot kết quả học tập) làm nguồn D… cho báo cáo. Mỗi tiêu chuẩn AUN-QA là một phần để AI soạn và người duyệt." onClose={onClose}>
    <form className="admin-form" onSubmit={submit}>
      {error && <Alert message={error} />}
      <label><span>Phiên bản CTĐT</span>
        <select value={versionId} onChange={(e) => setVersionId(e.target.value)} disabled={busy}>
          {versions.map((v) => <option key={v.id} value={v.id}>{v.versionCode}{v.isCurrent ? " (hiện hành)" : ""}</option>)}
        </select>
        <FieldError errors={fields.versionId} /></label>
      <label><span>Tên báo cáo (tuỳ chọn)</span>
        <input value={title} onChange={(e) => setTitle(e.target.value)} maxLength={200} placeholder="Để trống để hệ thống đặt tên" disabled={busy} />
        <FieldError errors={fields.title} /></label>
      <div className="dialog__actions">
        <button className="button button--ghost" type="button" onClick={onClose} disabled={busy}>Hủy</button>
        <button className="button button--primary" disabled={busy}>{busy ? "Đang tạo…" : "Tạo báo cáo"}</button>
      </div>
    </form>
  </Dialog>;
}

// --- One report: a card per AUN-QA criterion.
export function SelfAssessmentReportView() {
  const { id, canWrite } = useDossier();
  const reportId = Number(useParams().reportId);
  const navigate = useNavigate();
  const { confirm, confirmationDialog } = useConfirmDialog();
  const [report, setReport] = useState<SelfAssessmentReport | null>(null);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [busy, setBusy] = useState<string | null>(null);
  const [progress, setProgress] = useState<{ done: number; total: number; current: string } | null>(null);
  const stop = useRef(false);

  const load = useCallback(async () => {
    try { setReport(await dossierApi.report(id, reportId)); setError(""); }
    catch (caught) { setError(errorInfo(caught).message); }
  }, [id, reportId]);
  useEffect(() => { void load(); }, [load]);

  // Every call returns the whole report again.
  const run = useCallback(async (key: string, action: () => Promise<SelfAssessmentReport | void>, done?: string) => {
    setBusy(key); setError(""); setNotice("");
    try {
      const fresh = await action();
      if (fresh) setReport(fresh);
      if (done) setNotice(done);
      return true;
    } catch (caught) {
      setError(errorInfo(caught).message);
      return false;
    } finally { setBusy(null); }
  }, []);

  if (!Number.isInteger(reportId) || reportId < 1) return <Alert message="Mã báo cáo không hợp lệ." />;
  if (!report) return error ? <Alert message={error} onRetry={() => void load()} /> : <LoadingState />;

  const approved = report.status === "approved";
  const editable = canWrite && !approved;
  const waiting = report.sections.filter((s) => s.status === "pending" || s.status === "failed");
  const sectionsApproved = report.sections.filter((s) => s.status === "approved").length;
  const unsupported = report.sections.reduce((n, s) => n + s.unsupportedStatements, 0);

  async function generateAll(targets: SelfAssessmentSection[]) {
    stop.current = false;
    setError(""); setNotice("");
    let failed = 0;
    for (let i = 0; i < targets.length; i += 1) {
      if (stop.current) break;
      const s = targets[i];
      setProgress({ done: i, total: targets.length, current: `Tiêu chuẩn ${s.criterionCode}. ${s.criterionTitle}` });
      try { setReport(await dossierApi.generateSection(id, reportId, s.id)); }
      catch (caught) { failed += 1; setError(errorInfo(caught).message); }
    }
    setProgress(null);
    await load();
    setNotice(stop.current ? "Đã dừng soạn." : failed ? `Đã soạn xong, ${failed} tiêu chuẩn lỗi: thử lại từng tiêu chuẩn.` : "AI đã soạn xong các tiêu chuẩn.");
  }

  async function download(kind: "docx" | "pdf") {
    await run(`export-${kind}`, async () => {
      saveBlob(await dossierApi.exportReport(id, reportId, kind), `bao-cao-tu-danh-gia-${report!.programCode.toLowerCase()}-${reportId}.${kind}`);
    });
  }

  async function remove() {
    if (!await confirm({ title: "Xóa báo cáo này?", description: "Toàn bộ nội dung AI soạn và phần đã chỉnh sửa sẽ bị xóa.", tone: "danger", confirmLabel: "Xóa" })) return;
    if (await run("delete", () => dossierApi.deleteReport(id, reportId))) navigate(reportPath(id));
  }

  return <>
    <div className="dossier-reader__bar">
      <Link to={reportPath(id)}>← Danh sách báo cáo</Link>
      <span className="muted-text">Cập nhật {formatDate(report.updatedAt)}</span>
    </div>
    <h2 className="sa-title">{report.title}</h2>
    <dl className="dossier-summary">
      <div><dt>Trạng thái</dt><dd>{approved ? "Đã phê duyệt" : "Bản nháp"}</dd></div>
      <div><dt>Đã soạn</dt><dd>{report.sections.filter((s) => s.content).length}/{report.sections.length}</dd></div>
      <div><dt>Đã duyệt</dt><dd>{sectionsApproved}/{report.sections.length}</dd>
        <span className="dossier-progress"><span style={{ width: `${report.sections.length ? 100 * sectionsApproved / report.sections.length : 0}%` }} /></span></div>
      <div><dt>Mức trung bình</dt><dd>{report.averageRating ?? "—"}<small className="muted-text">/7</small></dd></div>
      <div><dt>Nhận định thiếu minh chứng</dt><dd>{unsupported}</dd></div>
    </dl>

    <div className="dossier-actions">
      {editable && !progress && waiting.length > 0 && <button className="button button--primary" disabled={!!busy}
        onClick={() => void generateAll(waiting)}>AI soạn {waiting.length} tiêu chuẩn chưa có nội dung</button>}
      {progress && <span className="sa-progress" role="status">
        Đang soạn {progress.done + 1}/{progress.total}: {progress.current}…
        <button className="button button--small button--ghost" onClick={() => { stop.current = true; }}>Dừng sau tiêu chuẩn này</button>
      </span>}
      {editable && <button className="button button--secondary" disabled={!!busy || !!progress || sectionsApproved < report.sections.length}
        title={sectionsApproved < report.sections.length ? "Duyệt tất cả tiêu chuẩn trước" : undefined}
        onClick={() => void run("approve", () => dossierApi.approveReport(id, reportId), "Đã phê duyệt báo cáo.")}>Phê duyệt báo cáo</button>}
      {canWrite && approved && <button className="button button--secondary" disabled={!!busy}
        onClick={() => void run("reopen", () => dossierApi.reopenReport(id, reportId), "Báo cáo đã mở lại để chỉnh sửa.")}>Mở lại báo cáo</button>}
      {canWrite && approved && !report.evidenceId && <button className="button button--secondary" disabled={!!busy}
        onClick={() => void run("save", () => dossierApi.saveReportAsEvidence(id, reportId), "Đã lưu báo cáo (DOCX) vào kho minh chứng.")}>Lưu vào kho minh chứng</button>}
      {report.evidenceId && <Link className="button button--ghost" to={`${roundPath(id)}/evidence/${report.evidenceId}`}>Xem trong kho minh chứng</Link>}
      <button className="button button--ghost" disabled={!!busy} onClick={() => void download("docx")}>{busy === "export-docx" ? "Đang xuất…" : "Xuất DOCX"}</button>
      <button className="button button--ghost" disabled={!!busy} onClick={() => void download("pdf")}>{busy === "export-pdf" ? "Đang xuất…" : "Xuất PDF"}</button>
      {editable && <button className="button button--danger" disabled={!!busy || !!progress} onClick={() => void remove()}>Xóa</button>}
    </div>
    {notice && <p className="sa-notice" role="status">{notice}</p>}
    {error && <Alert message={error} />}

    {report.sections.map((section) => <SectionCard key={section.id} report={report} section={section} editable={editable && !progress}
      busy={busy} run={run} />)}

    <FactsAppendix facts={report.facts} />
    {confirmationDialog}
  </>;
}

type Run = (key: string, action: () => Promise<SelfAssessmentReport | void>, done?: string) => Promise<boolean>;

function SectionCard({ report, section, editable, busy, run }: {
  report: SelfAssessmentReport; section: SelfAssessmentSection; editable: boolean; busy: string | null; run: Run;
}) {
  const { id } = useDossier();
  const [editing, setEditing] = useState(false);
  const key = (action: string) => `${action}-${section.id}`;
  const isApproved = section.status === "approved";
  const content = section.content;

  const regenerate = () => run(key("generate"), () => dossierApi.generateSection(id, report.id, section.id),
    `AI đã soạn tiêu chuẩn ${section.criterionCode}.`);

  // Approving needs a rating a person confirmed: without one, the suggestion is confirmed first.
  async function approve() {
    await run(key("approve"), async () => {
      let revision = section.revision;
      if (section.rating == null && content) {
        const saved = await dossierApi.updateSection(id, report.id, section.id, inputOf(section, content, section.suggestedRating, section.ratingRationale));
        revision = saved.sections.find((s) => s.id === section.id)!.revision;
      }
      return dossierApi.approveSection(id, report.id, section.id, revision);
    }, `Đã duyệt tiêu chuẩn ${section.criterionCode}.`);
  }

  return <section className={`sa-card sa-card--${section.status}`}>
    <header className="sa-card__head">
      <h3>Tiêu chuẩn {section.criterionCode}. {section.criterionTitle}</h3>
      <span className="sa-card__meta">
        <Chip kind="gap" value={sectionChip[section.status]} label={sectionLabels[section.status]} />
        {section.rating != null
          ? <span className="sa-rating" title={ratingLabels[section.rating]}>Mức {section.rating}/7</span>
          : section.suggestedRating != null && <span className="sa-rating sa-rating--suggested" title={ratingLabels[section.suggestedRating]}>AI gợi ý {section.suggestedRating}/7</span>}
      </span>
    </header>

    {section.error && <Alert message={section.error} />}
    {editing
      ? <SectionEditor report={report} section={section} onDone={() => setEditing(false)} run={run} busy={busy} />
      : !content
        ? <p className="dossier-panel__empty">Chưa có nội dung. {editable ? "Bấm “AI soạn” hoặc tự viết." : ""}</p>
        : <>
          {section.unsupportedStatements > 0 && <p className="sa-warning">
            {section.unsupportedStatements} nhận định về hiện trạng/điểm mạnh chưa dẫn được minh chứng: bổ sung minh chứng hoặc sửa lại trước khi duyệt.</p>}
          {parts.map(([part, label]) => <Statements key={part} label={label} items={content[part]} grounded={part === "situation" || part === "strengths"}
            sources={section.sources} facts={report.facts} />)}
          {content.missingEvidence.length > 0 && <div className="sa-part">
            <h4>Minh chứng cần bổ sung</h4>
            <ul>{content.missingEvidence.map((m) => <li key={m}>{m}</li>)}</ul>
          </div>}
          {(section.rating ?? section.suggestedRating) != null && <p className="sa-rationale">
            <strong>{section.rating != null ? "Mức tự đánh giá" : "Mức AI gợi ý"}: {section.rating ?? section.suggestedRating} – {ratingLabels[(section.rating ?? section.suggestedRating)!]}.</strong>
            {section.ratingRationale && <> {section.ratingRationale}</>}</p>}
          <p className="dossier-panel__hint">
            {section.model && <>Soạn bởi {section.model} ({section.promptVersion}){section.generatedAt && <> lúc {formatDate(section.generatedAt)}</>}. </>}
            {section.droppedRefs > 0 && <>Đã bỏ {section.droppedRefs} trích dẫn AI tự đặt ra không có trong hồ sơ. </>}
            {section.approvedAt && <>Duyệt lúc {formatDate(section.approvedAt)}.</>}
          </p>
        </>}

    {!editing && editable && <div className="dossier-actions sa-card__actions">
      {!isApproved && <button className="button button--small button--secondary" disabled={!!busy} onClick={() => void regenerate()}>
        {busy === key("generate") ? "AI đang soạn… (1–3 phút)" : content ? "AI soạn lại" : "AI soạn"}</button>}
      {!isApproved && <button className="button button--small button--ghost" disabled={!!busy} onClick={() => setEditing(true)}>{content ? "Chỉnh sửa" : "Tự viết"}</button>}
      {!isApproved && content && <button className="button button--small button--primary" disabled={!!busy || (section.rating == null && section.suggestedRating == null)}
        onClick={() => void approve()}>{section.rating == null && section.suggestedRating != null ? `Duyệt với mức ${section.suggestedRating}` : "Duyệt"}</button>}
      {isApproved && <button className="button button--small button--ghost" disabled={!!busy}
        onClick={() => void run(key("reopen"), () => dossierApi.reopenSection(id, report.id, section.id, section.revision))}>Mở lại để sửa</button>}
    </div>}
  </section>;
}

function inputOf(section: SelfAssessmentSection, content: ReportContent, rating: number | null, rationale: string | null) {
  return {
    revision: section.revision, situation: format(content.situation), strengths: format(content.strengths), weaknesses: format(content.weaknesses),
    improvements: format(content.improvements), missingEvidence: content.missingEvidence.join("\n"), rating, ratingRationale: rationale,
  };
}

function Statements({ label, items, grounded, sources, facts }: {
  label: string; items: ReportStatement[]; grounded: boolean; sources: ReportSource[]; facts: ReportFact[];
}) {
  if (items.length === 0) return <div className="sa-part"><h4>{label}</h4><p className="muted-text">—</p></div>;
  return <div className="sa-part">
    <h4>{label}</h4>
    <ul>{items.map((s, i) => <li key={i} className={grounded && s.refs.length === 0 ? "sa-unsupported" : undefined}>
      {s.text}
      {s.refs.map((r) => <RefChip key={r} reference={r} sources={sources} facts={facts} />)}
      {grounded && s.refs.length === 0 && <span className="sa-missing">thiếu minh chứng</span>}
    </li>)}</ul>
  </div>;
}

function RefChip({ reference, sources, facts }: { reference: string; sources: ReportSource[]; facts: ReportFact[] }) {
  const { id } = useDossier();
  const source = sources.find((s) => s.ref === reference);
  if (source?.evidenceId) return <Link className="dossier-cite sa-ref" to={`${roundPath(id)}/evidence/${source.evidenceId}`} title={source.title}>{reference}</Link>;
  const fact = facts.find((f) => f.ref === reference);
  return <a className="dossier-cite sa-ref sa-ref--fact" href={`#fact-${reference}`} title={fact ? `${fact.group}: ${fact.text}` : "Số liệu hệ thống"}>{reference}</a>;
}

function SectionEditor({ report, section, onDone, run, busy }: {
  report: SelfAssessmentReport; section: SelfAssessmentSection; onDone: () => void; run: Run; busy: string | null;
}) {
  const { id } = useDossier();
  const empty: ReportContent = { situation: [], strengths: [], weaknesses: [], improvements: [], missingEvidence: [] };
  const initial = inputOf(section, section.content ?? empty, section.rating ?? section.suggestedRating, section.ratingRationale);
  const [values, setValues] = useState(initial);
  const [fields, setFields] = useState<Record<string, string[]>>({});
  const saving = busy === `save-${section.id}`;
  const known = useMemo(() => [...section.sources.map((s) => `${s.ref}: ${s.title}`)], [section.sources]);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setFields({});
    const ok = await run(`save-${section.id}`, async () => {
      try { return await dossierApi.updateSection(id, report.id, section.id, values); }
      catch (caught) { setFields(errorInfo(caught).fields); throw caught; }
    }, `Đã lưu tiêu chuẩn ${section.criterionCode}.`);
    if (ok) onDone();
  }

  const set = (part: keyof typeof values) => (value: string) => setValues((v) => ({ ...v, [part]: value }));

  return <form className="admin-form sa-editor" onSubmit={submit}>
    <p className="dossier-panel__hint">
      Mỗi dòng là một nhận định. Dẫn nguồn bằng mã trong ngoặc vuông ở cuối dòng: [E12] là minh chứng có mã số 12 trong kho, [D3] là số liệu
      ở Phụ lục số liệu cuối trang. Có thể dẫn bất kỳ minh chứng nào của đợt kiểm định.
      {known.length > 0 && <> Nguồn đang dùng: {known.join("; ")}.</>}
    </p>
    {parts.map(([part, label]) => <label key={part}><span>{label}</span>
      <textarea rows={Math.min(10, Math.max(3, values[part as Part].split("\n").length + 1))} value={values[part as Part]}
        onChange={(e) => set(part)(e.target.value)} disabled={saving} />
    </label>)}
    <label><span>Minh chứng cần bổ sung (mỗi dòng một mục)</span>
      <textarea rows={3} value={values.missingEvidence} onChange={(e) => set("missingEvidence")(e.target.value)} disabled={saving} /></label>
    <FieldError errors={fields.content} />
    <label><span>Mức tự đánh giá{section.suggestedRating != null ? ` (AI gợi ý ${section.suggestedRating})` : ""}</span>
      <select value={values.rating ?? ""} onChange={(e) => setValues((v) => ({ ...v, rating: e.target.value ? Number(e.target.value) : null }))} disabled={saving}>
        <option value="">Chưa chọn</option>
        {Object.entries(ratingLabels).map(([value, text]) => <option key={value} value={value}>{value} – {text}</option>)}
      </select>
      <FieldError errors={fields.rating} /></label>
    <label><span>Lý do chọn mức</span>
      <textarea rows={2} maxLength={1000} value={values.ratingRationale ?? ""} onChange={(e) => setValues((v) => ({ ...v, ratingRationale: e.target.value }))} disabled={saving} />
      <FieldError errors={fields.ratingRationale} /></label>
    <div className="dialog__actions">
      <button className="button button--ghost" type="button" onClick={onDone} disabled={saving}>Hủy</button>
      <button className="button button--primary" disabled={saving}>{saving ? "Đang lưu…" : "Lưu"}</button>
    </div>
  </form>;
}

function FactsAppendix({ facts }: { facts: ReportFact[] }) {
  if (facts.length === 0) return null;
  const groups = [...new Set(facts.map((f) => f.group))];
  return <details className="dossier-criterion sa-facts">
    <summary>Phụ lục số liệu hệ thống ({facts.length} mục D…)</summary>
    {groups.map((g) => <div key={g}>
      <h4>{g}</h4>
      <ul>{facts.filter((f) => f.group === g).map((f) => <li key={f.ref} id={`fact-${f.ref}`}><span className="dossier-cite">{f.ref}</span> {f.text}</li>)}</ul>
    </div>)}
  </details>;
}
