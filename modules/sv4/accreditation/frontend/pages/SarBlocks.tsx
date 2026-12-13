import { Fragment, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { dossierApi } from "../api";
import type { SarBlock, SarDocument, SarSection } from "../types";
import { useDossier } from "./dossier-ui";

// Pieces of one cut SAR section shared by the SAR reader page and the quick quote dialog: paragraphs with the
// evidence codes the SAR cites, tables (cells kept, or the table as printed) and pictures, in reading order.

// Evidence codes the SAR cites, e.g. "[6.37 Phòng Khảo thí – Quy định …]" or "[H1.01.01.01]".
const CITATION = /(\[[^[\]\n]{1,160}\])/g;
// What the evidence store accepts as a code (EvidenceRules.CodePattern): letters, digits and . - _ /.
const WHOLE_CODE = /^[A-Za-z0-9][A-Za-z0-9._\-/]{0,59}$/;
// A code at the start of a longer citation, e.g. "6.37" in "6.37 Phòng Khảo thí – Quy định".
const LEADING_CODE = /^([A-Za-z]{0,3}\d+(?:[.\-/][A-Za-z0-9]+)+)\b/;

// Where a citation leads in the evidence store: an exact code, else a search. Temporary SAR excerpts are included
// ("kind=all"), so a code without a file still shows up as such.
export function citationTargets(citation: string): { label: string; search: string }[] {
  const inner = citation.slice(1, -1).trim();
  const parts = inner.split(/\s*[,;]\s*/).filter(Boolean);
  if (parts.length > 0 && parts.every((p) => WHOLE_CODE.test(p) && /\d/.test(p))) {
    return parts.map((p) => ({ label: p, search: `code=${encodeURIComponent(p.toUpperCase())}&kind=all` }));
  }
  const leading = LEADING_CODE.exec(inner)?.[1];
  const words = leading ?? inner.split(/\s+/).slice(0, 6).join(" ");
  return [{ label: inner, search: `q=${encodeURIComponent(words)}&kind=all` }];
}

export function Paragraph({ text }: { text: string }) {
  const { id } = useDossier();
  return <p>{text.split(CITATION).map((part, i) => {
    if (i % 2 === 0) return <Fragment key={i}>{part}</Fragment>;
    const targets = citationTargets(part);
    return <span key={i} className="dossier-cite">[{targets.map((t, j) => <Fragment key={j}>{j > 0 && ", "}
      <Link to={`/accreditation/rounds/${id}/evidence?${t.search}`} title="Tìm minh chứng này trong kho">{t.label}</Link></Fragment>)}]</span>;
  })}</p>;
}

export const pageOf = (locator: string | null) => {
  const page = /^Trang (\d+)/.exec(locator ?? "")?.[1];
  return page ? Number(page) : null;
};
export const isPdf = (sar: SarDocument) => sar.fileName.toLowerCase().endsWith(".pdf");

export function SectionPlace({ section }: { section: SarSection }) {
  return <>{section.locatorStart}{section.locatorEnd ? ` – ${section.locatorEnd}` : ""}
    {section.tableCount > 0 && <span className="dossier-tag dossier-figures">{section.tableCount} bảng</span>}
    {section.figureCount > 0 && <span className="dossier-tag dossier-figures">{section.figureCount} hình</span>}</>;
}

// Original files are fetched once per SAR (a SAR is a few MB) and shown from memory.
const originals = new Map<string, Promise<string>>();
export function originalUrl(id: number, sar: SarDocument) {
  const key = `${id}:${sar.id}`;
  let url = originals.get(key);
  if (!url) {
    url = dossierApi.sarOriginal(id, sar.id).then((blob) => URL.createObjectURL(new Blob([blob], { type: isPdf(sar) ? "application/pdf" : blob.type })));
    url.catch(() => originals.delete(key));
    originals.set(key, url);
  }
  return url;
}

// A picture cut out of the SAR. The bytes come as a download and are typed here; the server checked their signature.
export function BlockImage({ sarId, block }: { sarId: number; block: SarBlock }) {
  const { id } = useDossier();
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
export function BlockTable({ sarId, block }: { sarId: number; block: SarBlock }) {
  const [printed, setPrinted] = useState(false);
  const rows = block.rows ?? [];
  const first = !block.label?.endsWith("(tiếp)"); // a table that goes on from the page before has no header row
  return <div className="dossier-block-table">
    {printed ? <BlockImage sarId={sarId} block={block} /> : <figure className="dossier-block-figure">
      <div className="data-table-wrap"><table className="data-table dossier-sar-table">
        <tbody>{rows.map((row, r) => <tr key={r}>{row.map((cell, c) => r === 0 && first ? <th key={c} scope="col">{cell}</th> : <td key={c}>{cell}</td>)}</tr>)}</tbody>
      </table></div>
      <figcaption>{block.label} · {block.locator}</figcaption>
    </figure>}
    {block.contentType && <button className="button button--small button--ghost" type="button" onClick={() => setPrinted(!printed)}>
      {printed ? "Xem dạng bảng" : "Xem ảnh gốc của bảng"}</button>}
  </div>;
}

// The whole section in reading order. A section cut before the outline step existed has text only.
export function SectionBody({ sarId, section, focusId }: { sarId: number; section: SarSection; focusId?: number | null }) {
  if (!section.blocks?.length) {
    return <>{(section.text ?? "").split("\n").filter((p) => p.trim()).map((p, i) => <Paragraph key={i} text={p} />)}</>;
  }
  return <>{section.blocks.map((block) =>
    <div key={block.id} data-block={block.id} className={block.id === focusId ? "dossier-block--focus" : undefined}>
      {block.kind === "table" ? <BlockTable sarId={sarId} block={block} />
        : block.kind === "image" ? <BlockImage sarId={sarId} block={block} />
        : <Paragraph text={block.text ?? ""} />}
    </div>)}</>;
}
