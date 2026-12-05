import { Fragment, useCallback, useEffect, useRef, useState } from "react";
import { DialogFrame } from "../../../../../apps/web/src/components/Dialogs";
import { Link } from "react-router-dom";
import { Alert, EmptyState, errorInfo, LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { RequirementCheck, RubricQuote, SarBlock, SarDocument, SarSection, SectionClaimsStatus } from "../types";
import { Chip, saveBlob, useDossier } from "./dossier-ui";
import { RubricChecklist } from "./RubricChecklist";

// Evidence codes the SAR cites, e.g. "[6.37 Phòng Khảo thí – Quy định …]" or "[H1.01.01.01]".
const CITATION = /(\[[^[\]\n]{1,160}\])/g;
export const claimsLabels: Record<SectionClaimsStatus, string> = { queued: "Chờ AI phân tích", running: "AI đang phân tích", done: "Đã phân tích", failed: "Phân tích lỗi" };
export const analysing = (section: SarSection) => section.claimsStatus === "queued" || section.claimsStatus === "running";

function Paragraph({ text }: { text: string }) {
  return <p>{text.split(CITATION).map((part, i) =>
    i % 2 === 1 ? <span key={i} className="dossier-cite">{part}</span> : <Fragment key={i}>{part}</Fragment>)}</p>;
}

const pageOf = (locator: string | null) => /^Trang (\d+)$/.exec(locator ?? "")?.[1];
export const isPdf = (sar: SarDocument) => sar.fileName.toLowerCase().endsWith(".pdf");

export function SectionPlace({ section }: { section: SarSection }) {
  return <>{section.locatorStart}{section.locatorEnd ? ` – ${section.locatorEnd}` : ""}
    {section.tableCount > 0 && <span className="dossier-tag dossier-figures">{section.tableCount} bảng</span>}
    {section.figureCount > 0 && <span className="dossier-tag dossier-figures">{section.figureCount} hình</span>}</>;
}

// Original files are fetched once per SAR (a SAR is a few MB) and shown from memory.
const originals = new Map<string, Promise<string>>();
function originalUrl(id: number, sar: SarDocument) {
  const key = `${id}:${sar.id}`;
  let url = originals.get(key);
  if (!url) {
    url = dossierApi.sarOriginal(id, sar.id).then((blob) => URL.createObjectURL(new Blob([blob], { type: "application/pdf" })));
    url.catch(() => originals.delete(key));
    originals.set(key, url);
  }
  return url;
}

// A picture cut out of the SAR. The bytes come as a download and are typed here; the server checked their signature.
function BlockImage({ id, sarId, block }: { id: number; sarId: number; block: SarBlock }) {
  const [url, setUrl] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    let created: string | null = null;
    let disposed = false;
    dossierApi.sarBlockImage(id, sarId, block.id).then((blob) => {
      if (disposed) return;
      created = URL.createObjectURL(new Blob([blob], { type: block.contentType ?? "image/png" }));
      setUrl(created);
    }).catch(() => { if (!disposed) setFailed(true); });
    return () => { disposed = true; if (created) URL.revokeObjectURL(created); };
  }, [id, sarId, block.id, block.contentType]);
  return <figure className="dossier-block-figure">
    {url ? <img className="dossier-image" src={url} alt={`${block.label} trong SAR (${block.locator})`} />
      : failed ? <p className="muted-text">Không tải được hình.</p> : <LoadingState />}
    <figcaption>{block.label} · {block.locator}</figcaption>
  </figure>;
}

// The cells of a table and, from a PDF, the table as printed: narrow columns break words that only the picture shows whole.
function BlockTable({ id, sarId, block }: { id: number; sarId: number; block: SarBlock }) {
  const [printed, setPrinted] = useState(false);
  const rows = block.rows ?? [];
  const first = !block.label?.endsWith("(tiếp)"); // a table that goes on from the page before has no header row
  return <div className="dossier-block-table">
    {printed ? <BlockImage id={id} sarId={sarId} block={block} /> : <figure className="dossier-block-figure">
      <div className="data-table-wrap"><table className="data-table dossier-sar-table">
        <tbody>{rows.map((row, r) => <tr key={r}>{row.map((cell, c) => r === 0 && first ? <th key={c} scope="col">{cell}</th> : <td key={c}>{cell}</td>)}</tr>)}</tbody>
      </table></div>
      <figcaption>{block.label} · {block.locator}</figcaption>
    </figure>}
    {block.contentType && <button className="button button--small button--ghost" type="button" onClick={() => setPrinted(!printed)}>
      {printed ? "Xem dạng bảng" : "Xem ảnh gốc của bảng"}</button>}
  </div>;
}

// One SAR section as it was cut: paragraphs, tables (cells kept) and pictures in reading order, highlighted evidence
// codes, and the original page for checking a table or the layout. Opened from a rubric quote, it scrolls to the block
// the quote was found in and marks it (and the original opens at that block's page).
export function SarSectionReader({ id, sar, section, onClose, focus }: {
  id: number; sar: SarDocument; section: SarSection; onClose: () => void; focus?: RubricQuote | null;
}) {
  const [full, setFull] = useState<SarSection | null>(section.blocks ? section : null);
  const [pdf, setPdf] = useState<string | null>(null);
  const [opening, setOpening] = useState(false);
  const [error, setError] = useState("");
  const disposed = useRef(false);
  const article = useRef<HTMLElement>(null);
  const page = pageOf(focus?.locator ?? null) ?? pageOf(section.locatorStart);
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
        if (!disposed.current) setPdf(`${url}#page=${page ?? 1}`);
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
      {pdf ? <button className="button button--small button--secondary" onClick={() => setPdf(null)}>Xem bản đã cắt</button>
        : <button className="button button--small button--secondary" disabled={opening} onClick={() => void original()}>
          {opening ? "Đang mở…" : isPdf(sar) ? `Mở bản gốc${page ? ` tại trang ${page}` : ""}` : "Tải bản gốc"}</button>}
    </div>
    {error && <Alert message={error} />}
    {pdf ? <iframe className="dossier-pdf" title={`Bản gốc ${sar.fileName}`} src={pdf} />
      : full === null ? <LoadingState />
      : !full.blocks?.length // cut before the outline step existed: text only
        ? <article className="dossier-reader">{(full.text ?? "").split("\n").filter((p) => p.trim()).map((p, i) => <Paragraph key={i} text={p} />)}</article>
      : <article ref={article} className="dossier-reader">{full.blocks.map((block) =>
        <div key={block.id} data-block={block.id} className={block.id === focusId ? "dossier-block--focus" : undefined}>
          {block.kind === "table" ? <BlockTable id={id} sarId={sar.id} block={block} />
            : block.kind === "image" ? <BlockImage id={id} sarId={sar.id} block={block} />
            : <Paragraph text={block.text ?? ""} />}
        </div>)}</article>}
    {focus && !pdf && <p className="muted-text">Câu trích: “{focus.text}”{focusId === null ? " (nằm trên nhiều khối; xem trong phần này)" : ""}</p>}
  </DialogFrame>;
}

// What the SAR wrote for one requirement, readable before any AI analysis, and the button that asks the AI to analyse it.
// Uses the SAR of the gap matrix, else the newest SAR that has been cut.
export function RequirementSarPart({ requirementId, requirementCode, onAnalyzed }: { requirementId: number; requirementCode: string; onAnalyzed: () => void }) {
  const { id, report, canWrite } = useDossier();
  const [found, setFound] = useState<{ sar: SarDocument | null; section: SarSection | null; check: RequirementCheck | null } | null>(null);
  const [reading, setReading] = useState<{ focus: RubricQuote | null } | null>(null);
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
    onOpenQuote={(focus) => setReading({ focus })} /> : null;

  return <section className="dossier-criterion">
    <h2>SAR viết cho tiêu chí này</h2>
    {error && <Alert message={error} />}
    {found === null ? !error && <LoadingState />
      : !found.sar ? <EmptyState>Chưa có SAR được cắt theo mục lục. <Link to={`/accreditation/rounds/${id}/sar`}>Tải SAR lên</Link>.</EmptyState>
      : !found.section ? <><EmptyState>SAR “{found.sar.title}” không có phần viết riêng cho tiêu chí {requirementCode}.</EmptyState>{rubric}</>
      : <div className="dossier-sar-part">
        <p className="dossier-statement">{found.section.heading}</p>
        <p className="muted-text"><SectionPlace section={found.section} /> · {found.section.textLength.toLocaleString("vi-VN")} ký tự
          {found.section.claimsStatus && <> · <Chip kind="claims" value={found.section.claimsStatus} label={claimsLabels[found.section.claimsStatus]} /></>}</p>
        {found.section.claimsError && <p className="dossier-note">{found.section.claimsError}</p>}
        <p className="dossier-sar-part__preview">{found.section.preview}</p>
        <div className="dossier-actions">
          <button className="button button--small button--secondary" onClick={() => setReading({ focus: null })}>Đọc phần này</button>
          {canWrite && <button className="button button--small button--primary" disabled={busy || analysing(found.section)} onClick={() => void analyze()}
            title="Tách claim và chấm từng ý kiểm tra của tiêu chí theo rubric">
            {analysing(found.section) ? "AI đang phân tích…" : found.section.claimsStatus === "done" ? "Phân tích lại bằng AI" : "Phân tích tiêu chí này (AI)"}</button>}
        </div>
        {rubric}
      </div>}
    {reading && found?.sar && found.section && <SarSectionReader id={id} sar={found.sar} section={found.section} focus={reading.focus}
      onClose={() => setReading(null)} />}
  </section>;
}
