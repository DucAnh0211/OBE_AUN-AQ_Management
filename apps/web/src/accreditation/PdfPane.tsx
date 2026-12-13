import { useEffect, useRef, useState } from "react";
import { getDocument, GlobalWorkerOptions, type PDFDocumentProxy } from "pdfjs-dist";
import workerUrl from "pdfjs-dist/build/pdf.worker.min.mjs?url";

GlobalWorkerOptions.workerSrc = workerUrl;

// A PDF shown page by page inside the accreditation dossier (SAR reader, evidence viewer). Same approach as the
// knowledge source viewer, but the document stays open while the page changes, so a 100-page SAR is parsed once,
// and the canvas fits the width of its pane. `page` comes from outside (the part being read); the reader can turn
// pages here and come back to it.
export default function PdfPane({ url, page: wanted, homeLabel }: { url: string; page: number; homeLabel?: string }) {
  const frame = useRef<HTMLDivElement>(null);
  const canvas = useRef<HTMLCanvasElement>(null);
  const [pdf, setPdf] = useState<PDFDocumentProxy | null>(null);
  const [page, setPage] = useState(wanted);
  const [width, setWidth] = useState(0);
  const [error, setError] = useState("");
  const [rendered, setRendered] = useState(false);

  useEffect(() => { setPage(wanted); }, [wanted]);

  useEffect(() => {
    let disposed = false;
    setError(""); setPdf(null);
    const loading = getDocument({ url, useSystemFonts: true });
    loading.promise.then((doc) => { if (!disposed) setPdf(doc); })
      .catch(() => { if (!disposed) setError("Không hiển thị được PDF. Hãy tải bản gốc để xem."); });
    return () => { disposed = true; void loading.destroy(); };
  }, [url]);

  // Re-render when the pane is resized; steps of 16 px keep a window drag from redrawing on every pixel.
  useEffect(() => {
    const element = frame.current;
    if (!element) return;
    const observer = new ResizeObserver(([entry]) => setWidth(Math.floor(entry.contentRect.width / 16) * 16));
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  const total = pdf?.numPages ?? 0;
  const shown = total ? Math.min(Math.max(page, 1), total) : page;

  useEffect(() => {
    if (!pdf || !canvas.current || width < 64) return;
    let disposed = false;
    let cancel: (() => void) | undefined;
    setRendered(false);
    void pdf.getPage(shown).then(async (pdfPage) => {
      if (disposed || !canvas.current) return;
      const natural = pdfPage.getViewport({ scale: 1 });
      const sharpness = Math.min(window.devicePixelRatio || 1, 2);
      const viewport = pdfPage.getViewport({ scale: (width / natural.width) * sharpness });
      const element = canvas.current;
      element.width = Math.ceil(viewport.width);
      element.height = Math.ceil(viewport.height);
      const task = pdfPage.render({ canvas: element, viewport });
      cancel = () => task.cancel();
      await task.promise;
      if (!disposed) setRendered(true);
    }).catch(() => { if (!disposed) setError("Không vẽ được trang PDF. Hãy tải bản gốc để xem."); });
    return () => { disposed = true; cancel?.(); };
  }, [pdf, shown, width]);

  return <div className="pdf-pane">
    <div className="pdf-pane__controls">
      <button type="button" className="button button--small button--ghost" disabled={!pdf || shown <= 1} onClick={() => setPage(shown - 1)}
        aria-label="Trang trước">‹</button>
      <span aria-live="polite">{pdf ? `Trang ${shown} / ${total}` : "Đang mở PDF…"}</span>
      <button type="button" className="button button--small button--ghost" disabled={!pdf || shown >= total} onClick={() => setPage(shown + 1)}
        aria-label="Trang sau">›</button>
      {homeLabel && pdf && shown !== wanted && <button type="button" className="button button--small button--ghost" onClick={() => setPage(wanted)}>{homeLabel}</button>}
      <a className="button button--small button--ghost pdf-pane__open" href={`${url}#page=${shown}`} target="_blank" rel="noopener noreferrer">Mở trong tab mới ↗</a>
    </div>
    <div ref={frame} className="pdf-pane__page">
      {error ? <p className="muted-text" role="alert">{error}</p> : <>
        {!rendered && <p className="muted-text pdf-pane__loading" role="status">Đang hiển thị trang…</p>}
        <canvas ref={canvas} role="img" aria-label={`Bản gốc trang ${shown}`} data-rendered={rendered} />
      </>}
    </div>
  </div>;
}
