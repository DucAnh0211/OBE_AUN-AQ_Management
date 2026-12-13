import { lazy, Suspense, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { Alert, EmptyState, errorInfo, LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { GapRequirement, SarDocument, SarSection } from "../types";
import { GapChip, gapLabels, roundPath, saveBlob, useDossier } from "./dossier-ui";
import { isPdf, originalUrl, pageOf, SectionBody, SectionPlace } from "./SarBlocks";

const PdfPane = lazy(() => import("../../../../../apps/web/src/accreditation/PdfPane"));

const readable = (sar: SarDocument) => sar.sectionCount > 0 && (sar.status === "sectioned" || sar.status === "extracting");
const sizes = ["1rem", "1.125rem", "1.25rem"] as const;

type Prefs = { size: number; original: boolean };
const PREFS_KEY = "sv4.reader";

// Reading settings follow the person from one dossier to the next (this browser only).
function useReaderPrefs(): [Prefs, (change: Partial<Prefs>) => void] {
  const [prefs, setPrefs] = useState<Prefs>(() => {
    try {
      const saved = JSON.parse(localStorage.getItem(PREFS_KEY) ?? "{}") as Partial<Prefs>;
      return { size: Math.min(Math.max(Number(saved.size) || 0, 0), sizes.length - 1), original: saved.original === true };
    } catch { return { size: 0, original: false }; }
  });
  const update = useCallback((change: Partial<Prefs>) => setPrefs((current) => {
    const next = { ...current, ...change };
    try { localStorage.setItem(PREFS_KEY, JSON.stringify(next)); } catch { /* private mode: settings last for this visit */ }
    return next;
  }), []);
  return [prefs, update];
}

const sectionName = (s: SarSection) => s.requirementCode ? `Tiêu chí ${s.requirementCode}` : `Tiêu chuẩn ${s.criterionCode} (giới thiệu)`;
const shortName = (s: SarSection) => s.requirementCode ?? `TC ${s.criterionCode}`;

// The SAR as a book: its parts in AUN-QA order on the left, one part at a time in the middle, and the original PDF
// beside it at the same page on request. The place lives in the URL (?section= or ?req=, &block=) so a link to a
// passage can be shared; ←/→ turn to the previous or next part.
export function SarReaderPage() {
  const { id, report, canWrite } = useDossier();
  const [params, setParams] = useSearchParams();
  const [prefs, setPrefs] = useReaderPrefs();
  const [sars, setSars] = useState<SarDocument[] | null>(null);
  const [sections, setSections] = useState<SarSection[] | null>(null);
  const [full, setFull] = useState<SarSection | null>(null);
  const [pdfUrl, setPdfUrl] = useState<string | null>(null);
  const [filter, setFilter] = useState("");
  const [error, setError] = useState("");
  const cache = useRef(new Map<number, SarSection>());
  const main = useRef<HTMLElement>(null);

  useEffect(() => {
    let disposed = false;
    dossierApi.sars(id).then((items) => { if (!disposed) setSars(items.filter(readable)); })
      .catch((caught: unknown) => { if (!disposed) setError(errorInfo(caught).message); });
    return () => { disposed = true; };
  }, [id]);

  const wantedSar = Number(params.get("sar")) || null;
  const sar = sars?.find((s) => s.id === wantedSar) ?? sars?.find((s) => s.id === report.sar?.id) ?? sars?.[0] ?? null;

  useEffect(() => {
    if (!sar) return;
    let disposed = false;
    setSections(null);
    dossierApi.sarSections(id, sar.id).then((items) => { if (!disposed) setSections([...items].sort((a, b) => a.ordinal - b.ordinal)); })
      .catch((caught: unknown) => { if (!disposed) setError(errorInfo(caught).message); });
    return () => { disposed = true; };
  }, [id, sar]);

  const wantedSection = Number(params.get("section")) || null;
  const wantedReq = Number(params.get("req")) || null;
  const focusId = Number(params.get("block")) || null;
  const index = useMemo(() => {
    if (!sections?.length) return -1;
    const at = sections.findIndex((s) => wantedSection ? s.id === wantedSection : wantedReq ? s.requirementId === wantedReq : false);
    return at >= 0 ? at : 0;
  }, [sections, wantedSection, wantedReq]);
  const current = sections && index >= 0 ? sections[index] : null;
  const previous = sections && index > 0 ? sections[index - 1] : null;
  const next = sections && index >= 0 && index < sections.length - 1 ? sections[index + 1] : null;
  const missingReq = !!wantedReq && !wantedSection && !!sections && !sections.some((s) => s.requirementId === wantedReq);

  const go = useCallback((section: SarSection) => setParams((current) => {
    const nextParams = new URLSearchParams();
    const chosen = current.get("sar");
    if (chosen) nextParams.set("sar", chosen);
    nextParams.set("section", String(section.id));
    return nextParams;
  }), [setParams]);

  // The part being read, from memory when it was read before; the next part is fetched ahead.
  useEffect(() => {
    if (!sar || !current) { setFull(null); return; }
    let disposed = false;
    const fetch = (section: SarSection) => {
      const known = cache.current.get(section.id);
      if (known) return Promise.resolve(known);
      return dossierApi.sarSection(id, sar.id, section.id).then((loaded) => { cache.current.set(loaded.id, loaded); return loaded; });
    };
    const known = cache.current.get(current.id);
    setFull(known ?? null);
    if (!known) {
      fetch(current).then((loaded) => { if (!disposed) setFull(loaded); })
        .catch((caught: unknown) => { if (!disposed) setError(errorInfo(caught).message); });
    }
    if (next) void fetch(next).catch(() => undefined);
    return () => { disposed = true; };
  }, [id, sar, current, next]);

  // A new part starts at its top (or at the quoted block).
  useEffect(() => {
    if (!full || full.id !== current?.id) return;
    const block = focusId ? main.current?.querySelector(`[data-block="${focusId}"]`) : null;
    if (block) block.scrollIntoView({ block: "center" });
    else if (main.current && main.current.getBoundingClientRect().top < 0) main.current.scrollIntoView({ block: "start" });
  }, [full, current?.id, focusId]);

  useEffect(() => {
    function onKey(event: KeyboardEvent) {
      if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
      const target = event.target as HTMLElement | null;
      if (target?.closest("input, textarea, select, [contenteditable=true], [role=dialog]")) return;
      if (event.key === "ArrowLeft" && previous) { event.preventDefault(); go(previous); }
      if (event.key === "ArrowRight" && next) { event.preventDefault(); go(next); }
    }
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [previous, next, go]);

  const showOriginal = prefs.original && !!sar;
  useEffect(() => {
    if (!showOriginal || !sar || !isPdf(sar)) { setPdfUrl(null); return; }
    let disposed = false;
    originalUrl(id, sar).then((url) => { if (!disposed) setPdfUrl(url); })
      .catch((caught: unknown) => { if (!disposed) setError(errorInfo(caught).message); });
    return () => { disposed = true; };
  }, [showOriginal, id, sar]);

  const requirements = useMemo(() => new Map(report.criteria.flatMap((c) => c.requirements.map((r) => [r.code, r] as const))), [report.criteria]);
  const criterionTitles = useMemo(() => new Map(report.criteria.map((c) => [c.code, c.title])), [report.criteria]);
  const groups = useMemo(() => {
    const term = filter.trim().toLocaleLowerCase("vi");
    const found: { code: string; title: string; items: SarSection[] }[] = [];
    for (const s of sections ?? []) {
      const statement = s.requirementCode ? requirements.get(s.requirementCode)?.statement ?? "" : "";
      if (term && !`${s.requirementCode ?? ""} ${s.heading} ${statement}`.toLocaleLowerCase("vi").includes(term)) continue;
      let group = found.at(-1);
      if (!group || group.code !== s.criterionCode) {
        group = { code: s.criterionCode, title: criterionTitles.get(s.criterionCode) ?? "", items: [] };
        found.push(group);
      }
      group.items.push(s);
    }
    return found;
  }, [sections, filter, requirements, criterionTitles]);

  if (error && !sars) return <Alert message={error} />;
  if (sars === null || (sar && sections === null)) return <LoadingState />;
  if (!sar || !sections?.length) return <EmptyState>
    <strong>Chưa có SAR để đọc</strong>
    <span>SAR cần được tải lên và cắt theo tiêu chí AUN-QA trước.{canWrite && <> <Link to={`${roundPath(id)}/sar`}>Mở tab SAR &amp; claim</Link>.</>}</span>
  </EmptyState>;

  const requirement: GapRequirement | undefined = current?.requirementCode ? requirements.get(current.requirementCode) : undefined;
  const page = pageOf(current?.locatorStart ?? null) ?? 1;
  const tocSelect = <label className="dossier-toc-select"><span className="sr-only">Chọn phần SAR</span>
    <select value={current?.id ?? ""} onChange={(e) => { const s = sections.find((x) => x.id === Number(e.target.value)); if (s) go(s); }}>
      {groups.map((g) => <optgroup key={g.code} label={`Tiêu chuẩn ${g.code}. ${g.title}`}>
        {g.items.map((s) => <option key={s.id} value={s.id}>{shortName(s)} · {s.heading.slice(0, 70)}</option>)}
      </optgroup>)}
    </select></label>;

  return <div className={`dossier-reading${showOriginal ? " dossier-reading--original" : ""}`}>
    <nav className="dossier-toc" aria-label="Mục lục SAR">
      <div className="dossier-toc__head">
        <strong>{sar.title}</strong>
        <input type="search" value={filter} onChange={(e) => setFilter(e.target.value)} placeholder="Lọc theo mã hoặc chữ" aria-label="Lọc mục lục SAR" maxLength={80} />
      </div>
      {groups.length === 0 ? <p className="muted-text">Không có phần phù hợp.</p> : <ol className="dossier-toc__list">
        {groups.map((g) => <li key={g.code}>
          <span className="dossier-toc__criterion">Tiêu chuẩn {g.code}. {g.title}</span>
          <ol>{g.items.map((s) => {
            const r = s.requirementCode ? requirements.get(s.requirementCode) : undefined;
            return <li key={s.id}>
              <button type="button" className="dossier-toc__item" aria-current={s.id === current?.id ? "true" : undefined} onClick={() => go(s)}
                title={r?.statement ?? s.heading}>
                {r ? <span className={`dossier-dot dossier-dot--${r.status}`} title={gapLabels[r.status]} aria-hidden="true" /> : <span className="dossier-dot" aria-hidden="true" />}
                <span className="dossier-toc__code">{shortName(s)}</span>
                <span className="dossier-toc__text">{s.heading}</span>
              </button>
            </li>;
          })}</ol>
        </li>)}
      </ol>}
    </nav>

    <article ref={main} className="dossier-reading__main" aria-labelledby="reader-title">
      <div className="dossier-reading__tools">
        {tocSelect}
        {sars.length > 1 && <label className="dossier-reading__sar"><span className="sr-only">Chọn SAR</span>
          <select value={sar.id} onChange={(e) => setParams({ sar: e.target.value })}>
            {sars.map((s) => <option key={s.id} value={s.id}>{s.title}</option>)}
          </select></label>}
        <div className="dossier-segments" role="group" aria-label="Cỡ chữ">
          <button type="button" disabled={prefs.size === 0} onClick={() => setPrefs({ size: prefs.size - 1 })} aria-label="Chữ nhỏ hơn">A−</button>
          <button type="button" disabled={prefs.size === sizes.length - 1} onClick={() => setPrefs({ size: prefs.size + 1 })} aria-label="Chữ lớn hơn">A+</button>
        </div>
        <button type="button" className="button button--small button--secondary" aria-pressed={showOriginal} onClick={() => setPrefs({ original: !prefs.original })}>
          {showOriginal ? "Ẩn bản gốc" : "Xem bản gốc bên cạnh"}</button>
      </div>

      {error && <Alert message={error} />}
      {missingReq && <p className="dossier-note">SAR “{sar.title}” không có phần viết riêng cho tiêu chí này; đang mở phần đầu tiên.</p>}
      {current && <header className="dossier-reading__head">
        <p className="dossier-reading__eyebrow">Tiêu chuẩn {current.criterionCode}. {criterionTitles.get(current.criterionCode)}</p>
        <h2 id="reader-title">{sectionName(current)} {requirement && <GapChip status={requirement.status} />}</h2>
        {requirement && <p className="dossier-reading__statement">{requirement.statement}</p>}
        <p className="muted-text">Trong SAR: “{current.heading}” · <SectionPlace section={current} /></p>
        {requirement && <Link className="dossier-reading__more" to={`${roundPath(id)}/requirements/${requirement.id}`}>Xem minh chứng và đánh giá của tiêu chí {requirement.code} →</Link>}
      </header>}

      <div className="dossier-reader dossier-reading__text" style={{ fontSize: sizes[prefs.size] }}>
        {full && full.id === current?.id ? <SectionBody sarId={sar.id} section={full} focusId={focusId} /> : <LoadingState />}
      </div>

      <nav className="dossier-reading__pager" aria-label="Chuyển phần">
        {previous ? <button type="button" className="button button--secondary" onClick={() => go(previous)}>← {shortName(previous)}</button> : <span />}
        <span className="muted-text">{index + 1} / {sections.length}</span>
        {next ? <button type="button" className="button button--secondary" onClick={() => go(next)}>{shortName(next)} →</button> : <span />}
      </nav>
    </article>

    {showOriginal && <aside className="dossier-reading__original" aria-label="Bản gốc SAR">
      {isPdf(sar)
        ? pdfUrl ? <Suspense fallback={<LoadingState />}><PdfPane url={pdfUrl} page={page} homeLabel="Về trang của phần này" /></Suspense> : <LoadingState />
        : <div className="empty-state">
          <span>Bản gốc là {sar.fileName.split(".").pop()?.toUpperCase()}: không có số trang cố định để mở song song.</span>
          <button type="button" className="button button--small button--secondary" onClick={() => void dossierApi.sarOriginal(id, sar.id)
            .then((b) => saveBlob(b, sar.fileName)).catch((c: unknown) => setError(errorInfo(c).message))}>Tải bản gốc</button>
        </div>}
    </aside>}
  </div>;
}
