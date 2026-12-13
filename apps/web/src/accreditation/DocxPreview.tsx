import { useEffect, useState } from "react";

// What a Word evidence file says, read in the browser. mammoth turns the DOCX into plain semantic HTML (headings,
// lists, tables, pictures as data URLs); it is shown in a sandboxed frame without scripts, with a policy that loads
// nothing from outside and with links made inert, so nothing in an uploaded file can run, call home or navigate.
const style = `body{margin:0;padding:20px 26px;max-width:80ch;color:#1f1e1a;background:#fff;font:16px/1.7 "Source Serif 4",Georgia,"Times New Roman",serif;overflow-wrap:anywhere}
table{border-collapse:collapse;margin:12px 0;font:13px/1.5 Inter,"Segoe UI",Arial,sans-serif}td,th{padding:4px 8px;border:1px solid #d8d4c6;vertical-align:top}
img{max-width:100%;height:auto}h1,h2,h3,h4{line-height:1.3;font-weight:600}h1{font-size:1.5em}h2{font-size:1.3em}h3{font-size:1.12em}`;
const policy = "default-src 'none'; img-src data:; style-src 'unsafe-inline'";

function page(html: string) {
  const doc = new DOMParser().parseFromString(`<body>${html}</body>`, "text/html");
  doc.querySelectorAll("a[href]").forEach((a) => { if (!a.getAttribute("href")?.startsWith("#")) a.removeAttribute("href"); });
  return `<!doctype html><html lang="vi"><head><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="${policy}"><style>${style}</style></head><body>${doc.body.innerHTML}</body></html>`;
}

export default function DocxPreview({ data, title }: { data: ArrayBuffer; title: string }) {
  const [html, setHtml] = useState<string | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let disposed = false;
    setHtml(null); setError("");
    import("mammoth").then((mammoth) => mammoth.convertToHtml({ arrayBuffer: data }))
      .then((result) => { if (!disposed) setHtml(page(result.value)); })
      .catch(() => { if (!disposed) setError("Không đọc được tệp Word này. Hãy tải về để mở bằng Word."); });
    return () => { disposed = true; };
  }, [data]);
  if (error) return <p className="muted-text" role="alert">{error}</p>;
  if (html === null) return <p className="muted-text" role="status">Đang đọc tệp Word…</p>;
  return <>
    <iframe className="dossier-docx" sandbox="" srcDoc={html} title={`Nội dung tệp Word: ${title}`} />
    <p className="muted-text">Bản xem nhanh chỉ giữ chữ, bảng và hình; bố cục, đầu trang và chân trang chỉ có trong tệp gốc.</p>
  </>;
}
