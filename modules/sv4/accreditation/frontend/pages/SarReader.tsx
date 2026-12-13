import { lazy, Suspense, useCallback, useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { DialogFrame } from "../../../../../apps/web/src/components/Dialogs";
import { Alert, EmptyState, errorInfo, LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { RequirementCheck, RubricQuote, SarDocument, SarSection, SectionClaimsStatus } from "../types";
import { Chip, readerPath, saveBlob, useDossier } from "./dossier-ui";
import { RubricChecklist } from "./RubricChecklist";
import { isPdf, originalUrl, pageOf, SectionBody, SectionPlace } from "./SarBlocks";

const PdfPane = lazy(() => import("../../../../../apps/web/src/accreditation/PdfPane"));

export const claimsLabels: Record<SectionClaimsStatus, string> = { queued: "Chờ AI phân tích", running: "AI đang phân tích", done: "Đã phân tích", failed: "Phân tích lỗi" };
export const analysing = (section: SarSection) => section.claimsStatus === "queued" || section.claimsStatus === "running";

// A quick look at one SAR section from a rubric quote: scrolls to the block the quote was found in and marks it,
// with the original page beside it on request. Reading the SAR as a whole happens on the reader page.
export function SarQuoteDialog({ sar, section, onClose, focus }: {
  sar: SarDocument; section: SarSection; onClose: () => void; focus: RubricQuote | null;
}) {
  const { id } = useDossier();
  const [full, setFull] = useState<SarSection | null>(section.blocks ? section : null);
  const [pdf, setPdf] = useState<string | null>(null);
  const [opening, setOpening] = useState(false);
  const [error, setError] = useState("");
  const disposed = useRef(false);
  const article = useRef<HTMLElement>(null);
  const page = pageOf(focus?.locator ?? null) ?? pageOf(section.locatorStart) ?? 1;
  const focusId = focus?.blockId ?? null;

  useEffect(() => {
    if (!full || focusId === null) return;
    article.current?.querySelector(`[data-block="${focusId}"]`)?.scrollIntoView({ block: "center" });
  }, [full, focusId]);

  useEffect(() => {
    disposed.current = false;
    if (!section.blocks) {
      dossierApi.sarSection(id, sar.id, section.id).then((loaded) => { if (!disposed.current) setFull(loaded); })
        .catch((caught: unknown) => { if (!disposed.current) setError(errorInfo(caught).message); });
    }
    return () => { disposed.current = true; };
  }, [id, sar.id, section.id, section.blocks]);

  async function original() {
    setOpening(true); setError("");
    try {
      if (isPdf(sar)) {
        const url = await originalUrl(id, sar);
        if (!disposed.current) setPdf(url);
      } else {
        await saveBlob(await dossierApi.sarOriginal(id, sar.id), sar.fileName);
      }
    } catch (caught) { if (!disposed.current) setError(errorInfo(caught).message); }
    finally { if (!disposed.current) setOpening(false); }
  }

  const title = section.requirementCode ? `Tiêu chí ${section.requirementCode} trong SAR` : `Tiêu chuẩn ${section.criterionCode} trong SAR`;
  return <DialogFrame title={title} description={section.heading} onClose={onClose} className="dialog--reader">
    <div className="dossier-reader__bar">
      <span className="muted-text"><SectionPlace section={section} /></span>
      <div className="dossier-actions dossier-actions--tight">
        <Link className="button button--small button--ghost" to={readerPath(id, { section: section.id, block: focusId })}>Mở trong trình đọc</Link>
        {pdf ? <button className="button button--small button--secondary" onClick={() => setPdf(null)}>Xem bản đã cắt</button>
          : <button className="button button--small button--secondary" disabled={opening} onClick={() => void original()}>
            {opening ? "Đang mở…" : isPdf(sar) ? `Mở bản gốc tại trang ${page}` : "Tải bản gốc"}</button>}
      </div>
    </div>
    {error && <Alert message={error} />}
    {pdf ? <Suspense fallback={<LoadingState />}><PdfPane url={pdf} page={page} homeLabel="Về trang của câu trích" /></Suspense>
      : full === null ? <LoadingState />
      : <article ref={article} className="dossier-reader"><SectionBody sarId={sar.id} section={full} focusId={focusId} /></article>}
    {focus && !pdf && <p className="muted-text">Câu trích: “{focus.text}”{focusId === null ? " (nằm trên nhiều khối; xem trong phần này)" : ""}</p>}
  </DialogFrame>;
}

// What the SAR wrote for one requirement, readable before any AI analysis, and (school admin) the button that asks
// the AI to analyse it. Uses the SAR of the gap matrix, else the newest SAR that has been cut.
export function RequirementSarPart({ requirementId, requirementCode, onAnalyzed }: { requirementId: number; requirementCode: string; onAnalyzed: () => void }) {
  const { id, report, canWrite } = useDossier();
  const [found, setFound] = useState<{ sar: SarDocument | null; section: SarSection | null; check: RequirementCheck | null } | null>(null);
  const [quote, setQuote] = useState<RubricQuote | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    const sars = await dossierApi.sars(id);
    const sar = sars.find((s) => s.id === report.sar?.id) ?? sars.find((s) => s.sectionCount > 0) ?? null;
    const [sections, checks] = sar
      ? await Promise.all([dossierApi.sarSections(id, sar.id), dossierApi.checks(id, sar.id, requirementId)])
      : [[] as SarSection[], [] as RequirementCheck[]];
    return { sar, section: sections.find((s) => s.requirementId === requirementId) ?? null, check: checks[0] ?? null };
  }, [id, requirementId, report.sar?.id]);

  useEffect(() => {
    let disposed = false;
    setFound(null); setError("");
    load().then((value) => { if (!disposed) setFound(value); }).catch((caught: unknown) => { if (!disposed) setError(errorInfo(caught).message); });
    return () => { disposed = true; };
  }, [load]);

  // While the AI works on this section, look again every few seconds; reload the claims once it is done.
  const section = found?.section ?? null;
  useEffect(() => {
    if (!section || !analysing(section)) return;
    const timer = window.setTimeout(() => void load().then((value) => {
      setFound(value);
      if (value.section && !analysing(value.section)) onAnalyzed();
    }).catch(() => undefined), 3000);
    return () => window.clearTimeout(timer);
  }, [section, load, onAnalyzed]);

  async function analyze() {
    if (!found?.sar || !found.section) return;
    setBusy(true); setError("");
    try { const queued = await dossierApi.analyzeSection(id, found.sar.id, found.section.id); setFound({ ...found, section: queued }); }
    catch (caught) { setError(errorInfo(caught).message); }
    finally { setBusy(false); }
  }

  const rubric = found?.sar ? <RubricChecklist sarId={found.sar.id} check={found.check} hasSection={!!found.section}
    onChanged={(check) => { setFound((f) => f && { ...f, check }); onAnalyzed(); }}
    onOpenQuote={setQuote} /> : null;

  return <section className="dossier-criterion">
    <h2>SAR viết cho tiêu chí này</h2>
    {error && <Alert message={error} />}
    {found === null ? !error && <LoadingState />
      : !found.sar ? <EmptyState>Chưa có SAR được cắt theo mục lục.{canWrite && <> <Link to={`/accreditation/rounds/${id}/sar`}>Tải SAR lên</Link>.</>}</EmptyState>
      : !found.section ? <><EmptyState>SAR “{found.sar.title}” không có phần viết riêng cho tiêu chí {requirementCode}.</EmptyState>{rubric}</>
      : <div className="dossier-sar-part">
        <p className="dossier-statement">{found.section.heading}</p>
        <p className="muted-text"><SectionPlace section={found.section} />
          {canWrite && <> · {found.section.textLength.toLocaleString("vi-VN")} ký tự
            {found.section.claimsStatus && <> · <Chip kind="claims" value={found.section.claimsStatus} label={claimsLabels[found.section.claimsStatus]} /></>}</>}</p>
        {canWrite && found.section.claimsError && <p className="dossier-note">{found.section.claimsError}</p>}
        <p className="dossier-sar-part__preview">{found.section.preview}</p>
        <div className="dossier-actions">
          <Link className="button button--small button--secondary" to={readerPath(id, { section: found.section.id })}>Đọc phần này</Link>
          {canWrite && <button className="button button--small button--primary" disabled={busy || analysing(found.section)} onClick={() => void analyze()}
            title="Tách claim và chấm từng ý kiểm tra của tiêu chí theo rubric">
            {analysing(found.section) ? "AI đang phân tích…" : found.section.claimsStatus === "done" ? "Phân tích lại bằng AI" : "Phân tích tiêu chí này (AI)"}</button>}
        </div>
        {rubric}
      </div>}
    {quote && found?.sar && found.section && <SarQuoteDialog sar={found.sar} section={found.section} focus={quote} onClose={() => setQuote(null)} />}
  </section>;
}
