import { useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import Markdown from "react-markdown";
import remarkGfm from "remark-gfm";
import { ArrowSquareOut, CaretDown, Check, Copy, Database, FileText, Sparkle } from "@phosphor-icons/react";

type Citation = { key: string; title: string; locator: string; quote: string; url: string };
export type ChatAnswer = { parts: { text: string; citations: Citation[] }[]; notice: string | null; documentCount: number; chunkCount: number;
  databaseSources?: { title: string; url: string; hash: string }[] | null };
function RichText({ children }: { children: string }) {
  return <Markdown remarkPlugins={[remarkGfm]} skipHtml components={{ a: ({ children }) => <span>{children}</span> }}>{children}</Markdown>;
}

/** The assistant's identity mark, shared by answers, progress and failures so every assistant turn lines up. */
export function AssistantMark({ busy = false, large = false }: { busy?: boolean; large?: boolean }) {
  return <span className={`assistant-mark ${busy ? "is-busy" : ""} ${large ? "is-large" : ""}`} aria-hidden="true"><Sparkle size={large ? 20 : 14} weight="fill" /></span>;
}

function Sources({ label, icon, children }: { label: string; icon: ReactNode; children: ReactNode }) {
  return <details className="answer-sources">
    <summary>{icon}<span>{label}</span><CaretDown size={12} className="answer-sources__caret" aria-hidden="true" /></summary>
    <ol>{children}</ol>
  </details>;
}

export function ChatMessageView({ answer }: { answer: ChatAnswer }) {
  const [copied, setCopied] = useState(false);
  const text = answer.notice ?? answer.parts.map(p => p.text).join("\n\n");
  async function copy() { try { await navigator.clipboard.writeText(text); setCopied(true); setTimeout(() => setCopied(false), 1800); } catch { setCopied(false); } }
  const database = answer.databaseSources ?? [];
  return <div className="assistant-turn">
    <AssistantMark />
    <div className="assistant-message">
      {answer.notice && <div className="chat-markdown"><RichText>{answer.notice}</RichText></div>}
      {answer.parts.map((part, index) => <div key={index} className="answer-section">
        <div className="chat-markdown"><RichText>{part.text}</RichText></div>
        {part.citations.length > 0 && <Sources label={`${part.citations.length} nguồn tài liệu`} icon={<FileText size={14} aria-hidden="true" />}>
          {part.citations.map((c, i) => <li key={`${c.key}-${i}`}>
            <Link to={c.url} target="_blank" rel="noopener noreferrer"><span>{c.title}</span><small>{c.locator}</small><ArrowSquareOut size={14} aria-hidden="true" /></Link>
            {c.quote && <blockquote>{c.quote}</blockquote>}
          </li>)}
        </Sources>}
      </div>)}
      {database.length > 0 && <Sources label={`${database.length} nguồn dữ liệu hệ thống`} icon={<Database size={14} aria-hidden="true" />}>
        {database.map((source, i) => <li key={`${source.hash}-${i}`}><Link to={source.url} target="_blank" rel="noopener noreferrer"><span>{source.title}</span><ArrowSquareOut size={14} aria-hidden="true" /></Link></li>)}
        <li className="answer-sources__hint">Dữ liệu tại thời điểm trả lời. Mở nguồn để xem trạng thái hiện tại.</li>
      </Sources>}
      <div className="answer-actions">
        <button className="chat-icon" type="button" aria-label={copied ? "Đã sao chép" : "Sao chép câu trả lời"} title={copied ? "Đã sao chép" : "Sao chép"} onClick={() => void copy()}>{copied ? <Check size={15} /> : <Copy size={15} />}</button>
      </div>
    </div>
  </div>;
}
