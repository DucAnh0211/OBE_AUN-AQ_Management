import { useCallback, useEffect, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { ArrowClockwise, ArrowRight, List, WarningCircle } from "@phosphor-icons/react";
import { apiJson, getCurrentUser, type UserRole } from "../../../../shared/frontend/auth-client";
import { ChatComposer } from "./ChatComposer";
import { ChatSidebar } from "./ChatSidebar";
import { AssistantMark, ChatMessageView, type ChatAnswer } from "./ChatMessageView";
import { chatThreadsPath as base, ChatThreadsProvider, useChatThreads, type Thread } from "./ChatThreads";
import "./knowledge-chat.css";

type Exchange = { id: string; question: string; answer: ChatAnswer | null; status: string; phase: string; error: string | null };
type Detail = { thread: Thread; messages: Exchange[] };
const message = (e: unknown) => e instanceof Error ? e.message : "Chưa kết nối được. Bạn thử lại nhé.";
const phases: Record<string, string> = { queued: "Đang chờ trợ lý", route: "Đang suy nghĩ", conversation: "Đang soạn câu trả lời", retrieval: "Đang đọc tài liệu", complete: "Đang hoàn tất" };
// Starter questions match what each role may ask; the server enforces the same scope.
const suggestionsByRole: Record<UserRole, string[]> = {
  admin: ["Tỷ lệ đạt PLO của CTĐT hiện hành thế nào?", "Lớp học phần nào học kỳ này chưa công bố điểm?", "Tìm quy chế tốt nghiệp"],
  school_admin: ["Tỷ lệ đạt PLO của CTĐT hiện hành thế nào?", "Lớp học phần nào học kỳ này chưa công bố điểm?", "Tìm quy chế tốt nghiệp"],
  lecturer: ["Các lớp học phần tôi phụ trách học kỳ này", "Tỷ lệ đạt CLO của lớp tôi dạy", "Giải thích yêu cầu về chuẩn đầu ra trong AUN-QA"],
  student: ["Bảng điểm và GPA của tôi", "Tôi cần làm gì để đạt các chuẩn đầu ra PLO?", "Tìm quy chế tốt nghiệp"],
};

function Conversation() {
  const [params, setParams] = useSearchParams(); const selected = params.get("thread");
  const { refresh: refreshThreads } = useChatThreads();
  const selectedRef = useRef(selected); selectedRef.current = selected;
  const [detail, setDetail] = useState<Detail | null>(null); const [question, setQuestion] = useState("");
  const [error, setError] = useState(""); const [loading, setLoading] = useState(false); const [sending, setSending] = useState(false);
  const [pending, setPending] = useState(""); const [sidebarOpen, setSidebarOpen] = useState(false);
  const textarea = useRef<HTMLTextAreaElement>(null); const scroll = useRef<HTMLDivElement>(null); const nearBottom = useRef(true);
  const keepPending = useRef(false); // A thread created while sending must keep its pending bubble.

  useEffect(() => {
    setDetail(null); setError(""); nearBottom.current = true;
    if (keepPending.current) keepPending.current = false;
    else { setPending(""); setQuestion(""); }
    if (!selected) { setLoading(false); return; }
    const abort = new AbortController(); let timer: ReturnType<typeof setTimeout>;
    setLoading(true);
    async function refresh() {
      try {
        const value = await apiJson<Detail>(`${base}/${selected}`, { signal: abort.signal });
        if (abort.signal.aborted) return;
        setDetail(value); setLoading(false);
        timer = setTimeout(() => void refresh(), document.hidden ? 8000 : 1500);
      } catch (e) { if (!abort.signal.aborted) { setLoading(false); setError(message(e)); } }
    }
    void refresh(); return () => { abort.abort(); clearTimeout(timer); };
  }, [selected]);
  const messages = detail?.messages ?? [];
  const busy = sending || messages.some(m => ["queued", "processing"].includes(m.status));
  const last = messages.at(-1);
  useEffect(() => {
    if (nearBottom.current && scroll.current) scroll.current.scrollTo({ top: scroll.current.scrollHeight, behavior: "smooth" });
  }, [messages.length, last?.status, last?.phase, pending]);
  async function send(retry?: Exchange) {
    const asked = retry?.question ?? question.trim(); if (!asked || busy) return;
    setSending(true); setError(""); setPending(asked); nearBottom.current = true;
    let id = selected;
    try {
      if (!id) { const t = await apiJson<Thread>(base, { method: "POST" }); id = t.id; selectedRef.current = id; keepPending.current = true; setParams({ thread: id }); }
      await apiJson(`${base}/${id}/messages`, { method: "POST", body: JSON.stringify({ requestId: retry?.id ?? crypto.randomUUID(), question: asked }) });
      if (selectedRef.current === id) {
        setQuestion(""); const value = await apiJson<Detail>(`${base}/${id}`);
        if (selectedRef.current === id) setDetail(value);
      }
      await refreshThreads();
    } catch (e) { if (selectedRef.current === id) { setError(message(e)); if (!retry) setQuestion(asked); } }
    finally { setSending(false); setPending(""); textarea.current?.focus(); }
  }

  const empty = !loading && !sending && messages.length === 0 && !pending;
  const suggestions = suggestionsByRole[getCurrentUser()?.role ?? "student"];
  const closeSidebar = useCallback(() => setSidebarOpen(false), []);
  return <section className="chat-studio" aria-label="Trợ lý">
    <ChatSidebar open={sidebarOpen} onClose={closeSidebar} />
    <div className={`conversation-main ${empty ? "is-empty" : ""}`}>
      <header className="conversation-header">
        <button className="chat-icon conversation-header__menu" type="button" aria-label="Mở danh sách cuộc trò chuyện" onClick={() => setSidebarOpen(true)}><List size={18} /></button>
        <h1>{detail?.thread.title ?? (loading ? "" : "Cuộc trò chuyện mới")}</h1>
      </header>
      <div className="conversation-scroll" ref={scroll} onScroll={() => { const el = scroll.current; if (el) nearBottom.current = el.scrollHeight - el.scrollTop - el.clientHeight < 100; }}>
        <div className="conversation-content">
          {empty && <div className="chat-welcome">
            <AssistantMark large />
            <h2>Tôi có thể giúp gì cho bạn?</h2>
            <p>Hỏi về tài liệu, quy chế, chương trình đào tạo và chuẩn đầu ra. Mỗi câu trả lời đều kèm nguồn để bạn kiểm chứng.</p>
            <div className="chat-suggestions" aria-label="Câu hỏi gợi ý">{suggestions.map(text => <button key={text} type="button" onClick={() => { setQuestion(text); textarea.current?.focus(); }}><span>{text}</span><ArrowRight size={15} aria-hidden="true" /></button>)}</div>
          </div>}
          {loading && !pending && <p className="chat-loading" role="status">Đang mở cuộc trò chuyện…</p>}
          {messages.map(m => <div className="conversation-turn" key={m.id}>
            <div className="human-message"><p>{m.question}</p></div>
            {m.answer && <ChatMessageView answer={m.answer} />}
            {["queued", "processing"].includes(m.status) && <div className="assistant-turn assistant-thinking" role="status"><AssistantMark busy /><span>{phases[m.phase] ?? "Đang suy nghĩ"}</span><span className="thinking-dots"><i /><i /><i /></span></div>}
            {m.status === "failed" && <div className="assistant-turn"><AssistantMark /><div className="chat-alert" role="alert"><WarningCircle size={18} aria-hidden="true" /><p>{m.error ?? "Trợ lý chưa trả lời được câu này."}</p><button type="button" onClick={() => void send(m)} disabled={busy}><ArrowClockwise size={15} aria-hidden="true" />Thử lại</button></div></div>}
          </div>)}
          {pending && !messages.some(m => m.question === pending && ["queued", "processing"].includes(m.status)) && <div className="human-message"><p>{pending}</p></div>}
        </div>
      </div>
      <div className="composer-dock">
        {error && <div className="chat-alert" role="alert"><WarningCircle size={18} aria-hidden="true" /><p>{error}</p></div>}
        <ChatComposer textareaRef={textarea} value={question} placeholder="Bạn muốn hỏi điều gì?" disabled={busy} onChange={setQuestion} onSubmit={() => void send()} />
        <p className="composer-note">AI có thể nhầm lẫn. Hãy kiểm tra nguồn trước khi sử dụng thông tin.</p>
      </div>
    </div>
  </section>;
}

export function KnowledgeChatPage() {
  return <ChatThreadsProvider><Conversation /></ChatThreadsProvider>;
}
