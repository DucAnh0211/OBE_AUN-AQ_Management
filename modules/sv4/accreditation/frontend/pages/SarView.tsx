import { type FormEvent, useCallback, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { useConfirmDialog } from "../../../../../apps/web/src/components/Dialogs";
import { Alert, EmptyState, errorInfo, formatDate, LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { AiUsageSummary, RequirementCheck, SarDocument, SarSection } from "../types";
import { checkLabels, Chip, KnowledgeChip, saveBlob, sarLabels, useDossier } from "./dossier-ui";

const operationLabels: Record<AiUsageSummary["operation"], string> = { claims: "Tách claim", rubric: "Chấm rubric", evidence: "Đọc minh chứng", suggestions: "Gợi ý minh chứng" };

// Tokens and time the AI spent on this round, per operation and model (failed calls are not counted).
function UsageTable({ usage }: { usage: AiUsageSummary[] }) {
  if (usage.length === 0) return null;
  return <details className="dossier-criterion"><summary>Chi phí AI của đợt kiểm định</summary>
    <div className="data-table-wrap"><table className="data-table">
      <thead><tr><th>Việc</th><th>Model</th><th className="align-right">Lượt</th><th className="align-right">Lời gọi LLM</th>
        <th className="align-right">Token vào</th><th className="align-right">Token ra</th><th className="align-right">Thời gian</th></tr></thead>
      <tbody>{usage.map((u) => <tr key={`${u.operation}-${u.model}`}>
        <td>{operationLabels[u.operation]}</td><td>{u.model}</td><td className="align-right">{u.records}</td><td className="align-right">{u.calls}</td>
        <td className="align-right">{u.inputTokens.toLocaleString("vi-VN")}</td><td className="align-right">{u.outputTokens.toLocaleString("vi-VN")}</td>
        <td className="align-right">{Math.round(u.durationMs / 1000).toLocaleString("vi-VN")} s</td>
      </tr>)}</tbody>
    </table></div>
  </details>;
}
import { OutlineMapping } from "./OutlineMapping";
import { analysing, claimsLabels, SarSectionReader, SectionPlace } from "./SarReader";

const running = (sar: SarDocument) => sar.status === "uploaded" || sar.status === "cutting" || sar.status === "extracting";
const cut = (sar: SarDocument) => sar.status === "sectioned" || sar.status === "extracting";

// AI SAR check: upload → outline read → the outline mapped to AUN-QA by a person → content cut into text, tables and
// images → read per requirement → AI claims per requirement on request.
export function SarView() {
  const { id, report, canWrite, reload } = useDossier();
  const { confirm, confirmationDialog } = useConfirmDialog();
  const [sars, setSars] = useState<SarDocument[] | null>(null);
  const [selected, setSelected] = useState<number | null>(null);
  const [sections, setSections] = useState<SarSection[] | null>(null);
  const [checks, setChecks] = useState<Map<number, RequirementCheck>>(new Map());
  const [usage, setUsage] = useState<AiUsageSummary[]>([]);
  const [notice, setNotice] = useState("");
  const [reading, setReading] = useState<SarSection | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [title, setTitle] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    try {
      const items = await dossierApi.sars(id);
      setSars(items);
      setSelected((current) => current && items.some((s) => s.id === current) ? current : items[0]?.id ?? null);
    } catch (caught) { setError(errorInfo(caught).message); }
  }, [id]);

  useEffect(() => { void load(); }, [load]);
  const sar = sars?.find((s) => s.id === selected) ?? null;

  // Poll while the worker runs; refresh the gap report once it finishes.
  useEffect(() => {
    if (!sar || !running(sar)) return;
    const timer = window.setTimeout(() => void dossierApi.sar(id, sar.id).then((fresh) => {
      setSars((items) => items?.map((s) => s.id === fresh.id ? fresh : s) ?? null);
      if (!running(fresh)) void reload();
    }).catch(() => undefined), 3000);
    return () => window.clearTimeout(timer);
  }, [id, sar, reload]);

  // Sections are reloaded when another SAR is selected, its state changes or the AI adds claims.
  const sarId = sar?.id ?? null;
  const sectionCount = sar?.sectionCount ?? 0;
  const sarStatus = sar?.status ?? null;
  const claimCount = sar?.claimCount ?? 0;
  const loadSections = useCallback(async () => {
    if (sarId === null || sectionCount === 0) { setSections(null); setChecks(new Map()); return; }
    try {
      const [items, found, spent] = await Promise.all([dossierApi.sarSections(id, sarId), dossierApi.checks(id, sarId), dossierApi.aiUsage(id)]);
      setSections(items);
      setChecks(new Map(found.map((c) => [c.requirementId, c])));
      setUsage(spent);
    }
    catch (caught) { setError(errorInfo(caught).message); }
  }, [id, sarId, sectionCount]);
  useEffect(() => { void loadSections(); }, [loadSections, sarStatus, claimCount]);
  useEffect(() => { setReading(null); }, [sarId]);

  async function act(action: () => Promise<unknown>) {
    setBusy(true); setError("");
    try { await action(); await load(); await loadSections(); }
    catch (caught) { setError(errorInfo(caught).message); }
    finally { setBusy(false); }
  }

  // The cut content is replaced by the next one, so it is confirmed first.
  async function reopen(target: SarDocument) {
    if (!await confirm({ title: target.nodeCount ? "Ghép lại mục lục?" : "Đọc mục lục của SAR?",
      description: `${target.sectionCount} phần đã cắt của “${target.title}” sẽ bị xóa và được cắt lại sau khi bạn xác nhận việc ghép. File SAR gốc được giữ nguyên.`,
      confirmLabel: "Tiếp tục" })) return;
    setSelected(target.id);
    await act(() => dossierApi.reopenOutline(id, target.id));
  }

  async function upload(event: FormEvent) {
    event.preventDefault();
    if (!file) return;
    setBusy(true); setError("");
    try {
      const created = await dossierApi.uploadSar(id, file, title.trim());
      setFile(null); setTitle("");
      (event.target as HTMLFormElement).reset();
      await load();
      setSelected(created.id);
    } catch (caught) { setError(errorInfo(caught).message); }
    finally { setBusy(false); }
  }

  const requirementId = (code: string | null) => report.criteria.flatMap((c) => c.requirements).find((r) => r.code === code)?.id;
  // While sections wait for the AI, the section list (and with it the rubric results) is refreshed.
  const waiting = sections?.some(analysing) ?? false;
  useEffect(() => {
    if (!waiting) return;
    const timer = window.setTimeout(() => void loadSections().then(() => reload()), 4000);
    return () => window.clearTimeout(timer);
  }, [waiting, sections, loadSections, reload]);

  async function analyzeAll(target: SarDocument) {
    if (!await confirm({ title: "Phân tích toàn bộ SAR bằng AI?",
      description: "Mọi phần chưa phân tích (hoặc bị lỗi) được xếp hàng: AI tách claim rồi chấm từng ý kiểm tra của tiêu chí. Tiêu chí mà SAR không có mục được ghi là thiếu, không gọi AI. Phần đã chấm với nội dung không đổi không bị chấm lại. Việc này gọi LLM nhiều lần và tốn phí.",
      confirmLabel: "Phân tích" })) return;
    setNotice("");
    await act(async () => {
      const result = await dossierApi.analyzeAll(id, target.id);
      setNotice(`Đã xếp hàng ${result.queuedSections} phần cho AI; ${result.noSectionRequirements} tiêu chí SAR không có mục được ghi là thiếu.`);
      await reload();
    });
  }

  return <>
    {error && <Alert message={error} onRetry={() => void load()} />}
    {canWrite && <form className="dossier-filters" onSubmit={upload}>
      <label>File SAR (nên dùng DOCX hoặc PDF xuất từ Word)<input type="file" accept=".pdf,.docx,.txt,.md" onChange={(e) => setFile(e.target.files?.[0] ?? null)} disabled={busy} required /></label>
      <label>Tên<input value={title} onChange={(e) => setTitle(e.target.value)} maxLength={200} placeholder="Ví dụ: SAR CTĐT 2026" disabled={busy} /></label>
      <button className="button button--primary" disabled={busy || !file}>{busy ? "Đang tải…" : "Tải SAR lên"}</button>
    </form>}
    {sars === null ? <LoadingState /> : sars.length === 0 ? <EmptyState>Chưa có SAR nào cho đợt kiểm định này.</EmptyState> :
      <div className="data-table-wrap"><table className="data-table">
        <thead><tr><th>SAR</th><th>Trạng thái</th><th className="align-right">Mục lục</th><th className="align-right">Phần</th><th className="align-right">Claim</th><th>Cập nhật</th><th className="align-right">Thao tác</th></tr></thead>
        <tbody>{sars.map((s) => <tr key={s.id} aria-selected={s.id === selected}>
          <td><button className="link-button" onClick={() => setSelected(s.id)}>{s.title}</button><br /><small className="muted-text">{s.fileName}</small></td>
          <td><Chip kind="sar" value={s.status} label={sarLabels[s.status]} />{report.sar?.id === s.id && <small className="muted-text"> · dùng cho ma trận</small>}{s.knowledgeStatus && <><br /><KnowledgeChip status={s.knowledgeStatus} /></>}</td>
          <td className="align-right">{s.nodeCount ? `${s.nodeCount - s.unreviewedNodeCount}/${s.nodeCount}` : "—"}</td>
          <td className="align-right">{s.sectionCount}</td>
          <td className="align-right">{s.claimCount}{s.proposedClaimCount ? ` (${s.proposedClaimCount} chờ duyệt)` : ""}</td>
          <td>{formatDate(s.updatedAt)}</td>
          <td><div className="table-actions">
            {canWrite && s.status === "failed" && <button className="button button--small" disabled={busy} onClick={() => void act(() => dossierApi.processSar(id, s.id))}>Xử lý lại</button>}
            {canWrite && s.status === "sectioned" && s.claimCount === 0 &&
              <button className="button button--small button--ghost" disabled={busy} onClick={() => void reopen(s)}>{s.nodeCount ? "Ghép lại mục lục" : "Đọc mục lục"}</button>}
          </div></td>
        </tr>)}</tbody>
      </table></div>}

    {sar && <section className="dossier-criterion dossier-detail" aria-live="polite">
      <h2>{sar.title}</h2>
      {running(sar) && <p className="muted-text">{sarLabels[sar.status]}… trang tự cập nhật.</p>}
      {sar.error && <Alert message={sar.error} />}
      {sar.warning && <p className="dossier-note">{sar.warning}</p>}
      {sar.model && <p className="muted-text">Claim do {sar.model} tách ({sar.promptVersion}). Mỗi claim kèm câu trích nguyên văn; claim không có trong văn bản đã bị loại.</p>}
      {notice && <p className="dossier-note">{notice}</p>}
      {cut(sar) && <div className="dossier-actions">
        {canWrite && <button className="button button--small button--primary" disabled={busy || waiting} onClick={() => void analyzeAll(sar)}
          title="Tách claim và chấm rubric cho mọi tiêu chí chưa phân tích">{waiting ? "AI đang phân tích…" : "Phân tích tất cả (AI)"}</button>}
        {checks.size > 0 && <button className="button button--small button--secondary" disabled={busy}
          onClick={() => void dossierApi.checksCsv(id, sar.id).then((b) => saveBlob(b, `sar-${sar.id}-rubric.csv`)).catch((c: unknown) => setError(errorInfo(c).message))}>
          Tải kết quả chấm (CSV)</button>}
        {checks.size > 0 && <span className="muted-text">{[...checks.values()].filter((c) => c.status === "done" || c.status === "no_section").length}/{report.summary.requirements} tiêu chí đã chấm</span>}
      </div>}
    </section>}
    {sar && cut(sar) && <UsageTable usage={usage} />}
    {sar?.status === "outlined" && <OutlineMapping sar={sar} onChanged={async () => { await load(); }} />}
    {sar && cut(sar) && (sections === null ? (sar.sectionCount ? <LoadingState /> : null) : sections.length === 0 ? null :
      <section className="dossier-criterion" aria-label="Các phần SAR theo tiêu chí">
        <div className="data-table-wrap"><table className="data-table dossier-table">
          <thead><tr><th>Tiêu chí</th><th>Tiêu đề trong SAR</th><th>Vị trí</th><th>AI</th><th>Rubric</th><th className="align-right">Thao tác</th></tr></thead>
          <tbody>{sections.map((section) => {
            const target = requirementId(section.requirementCode);
            const check = section.requirementId ? checks.get(section.requirementId) : undefined;
            return <tr key={section.id}>
              <td>{target ? <Link className="dossier-code" to={`/accreditation/rounds/${id}/requirements/${target}`}>{section.requirementCode}</Link>
                : <span className="dossier-code">TC {section.criterionCode}</span>}</td>
              <td className="dossier-statement">{section.heading}</td>
              <td><SectionPlace section={section} /></td>
              <td>{section.claimsStatus ? <Chip kind="claims" value={section.claimsStatus} label={claimsLabels[section.claimsStatus]} title={section.claimsError ?? undefined} />
                : <span className="muted-text">Chưa phân tích</span>}{section.claimCount > 0 && <small className="muted-text"> · {section.claimCount} claim</small>}</td>
              <td>{!section.requirementId ? <span className="muted-text">—</span>
                : !check ? <span className="muted-text">Chưa chấm</span>
                : check.status === "done" ? <span title={check.error ?? undefined}>{check.counts.addressed}/{check.counts.total} ý đáp ứng</span>
                : <Chip kind="check" value={check.status} label={checkLabels[check.status]} title={check.error ?? undefined} />}</td>
              <td><div className="table-actions">
                <button className="button button--small" onClick={() => setReading(section)} title={`${section.textLength.toLocaleString("vi-VN")} ký tự`}>Đọc</button>
                {canWrite && <button className="button button--small button--secondary" disabled={busy || analysing(section)}
                  onClick={() => void act(() => dossierApi.analyzeSection(id, sar.id, section.id))}>{analysing(section) ? "Đang phân tích…" : "Phân tích AI"}</button>}
              </div></td>
            </tr>;
          })}</tbody>
        </table></div>
      </section>)}
    {sar && reading && <SarSectionReader id={id} sar={sar} section={reading} onClose={() => setReading(null)} />}
    {confirmationDialog}
  </>;
}
