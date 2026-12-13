import Markdown from "react-markdown";
import remarkGfm from "remark-gfm";

// A Markdown or plain-text evidence file shown as text. Raw HTML in the file is skipped and links stay inert
// (an uploaded file is not trusted), as in the knowledge chat.
export default function EvidenceText({ text, markdown }: { text: string; markdown: boolean }) {
  if (!markdown) return <pre className="dossier-doc-text">{text}</pre>;
  return <div className="dossier-doc-markdown">
    <Markdown remarkPlugins={[remarkGfm]} skipHtml components={{ a: ({ children }) => <span className="dossier-doc-link">{children}</span> }}>{text}</Markdown>
  </div>;
}
