import { useEffect, useState } from "react";
import { createPortal } from "react-dom";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { NotePencil, ShieldCheck, Trash, X } from "@phosphor-icons/react";
import { apiJson, getCurrentUser, type UserRole } from "../../../../shared/frontend/auth-client";
import { useConfirmDialog } from "../components/Dialogs";
import { useChatThreads, type Thread } from "./ChatThreads";

// What the assistant may read for each role; the server enforces the same boundary.
const scopeByRole: Record<UserRole, string> = {
  admin: "Toàn bộ tài liệu, chương trình đào tạo và kết quả học tập của trường đang chọn.",
  school_admin: "Toàn bộ tài liệu, chương trình đào tạo và kết quả học tập của trường.",
  lecturer: "Tài liệu chung của trường và dữ liệu của các lớp học phần bạn được phân công.",
  student: "Quy chế, tài liệu chung, bảng điểm và chuẩn đầu ra của chính bạn.",
};

function groupByRecency(threads: Thread[]) {
  const startOfToday = new Date(); startOfToday.setHours(0, 0, 0, 0);
  const today = startOfToday.getTime(); const week = today - 6 * 86400000;
  const groups: { label: string; items: Thread[] }[] = [{ label: "Hôm nay", items: [] }, { label: "7 ngày qua", items: [] }, { label: "Trước đó", items: [] }];
  for (const thread of threads) {
    const time = new Date(thread.updatedAt).getTime();
    groups[time >= today ? 0 : time >= week ? 1 : 2].items.push(thread);
  }
  return groups.filter(group => group.items.length);
}

export function ChatSidebar({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { threads, hasMore, error, loadMore, remove } = useChatThreads();
  const { confirm, confirmationDialog } = useConfirmDialog();
  const [params] = useSearchParams(); const selected = params.get("thread");
  const navigate = useNavigate();
  const [actionError, setActionError] = useState("");
  const [school, setSchool] = useState("");
  const role = getCurrentUser()?.role ?? "student";

  useEffect(() => {
    apiJson<{ name: string } | null>("/api/auth/school").then(r => setSchool(r?.name ?? "Toàn hệ thống")).catch(() => setSchool(""));
  }, []);
  useEffect(() => {
    if (!open) return;
    const close = (event: KeyboardEvent) => { if (event.key === "Escape") onClose(); };
    document.addEventListener("keydown", close); return () => document.removeEventListener("keydown", close);
  }, [open, onClose]);

  async function removeThread(id: string, title: string) {
    if (!await confirm({ title: "Xóa cuộc trò chuyện?", description: `“${title}” và lịch sử sẽ được xóa. Tài liệu Knowledge Base vẫn được giữ.`, confirmLabel: "Xóa cuộc trò chuyện", tone: "danger" })) return;
    setActionError("");
    try { await remove(id); if (selected === id) navigate("/knowledge/chat"); }
    catch (caught) { setActionError(caught instanceof Error ? caught.message : "Chưa xóa được cuộc trò chuyện."); }
  }

  const note = actionError || error;
  return <>
    {open && <div className="chat-sidebar__backdrop" onClick={onClose} aria-hidden="true" />}
    <aside className={`chat-sidebar ${open ? "is-open" : ""}`} aria-label="Cuộc trò chuyện">
      <div className="chat-sidebar__top">
        <Link className="chat-new" to="/knowledge/chat" onClick={onClose}><NotePencil size={16} aria-hidden="true" />Cuộc trò chuyện mới</Link>
        <button className="chat-icon chat-sidebar__close" type="button" aria-label="Đóng danh sách" onClick={onClose}><X size={16} /></button>
      </div>
      <nav className="chat-sidebar__list" aria-label="Lịch sử trò chuyện">
        {note && <p className="recents-note" role="alert">{note}</p>}
        {!note && threads.length === 0 && <p className="recents-note">Các cuộc trò chuyện của bạn sẽ hiện ở đây.</p>}
        {groupByRecency(threads).map(group => <section key={group.label} className="recent-group">
          <h2>{group.label}</h2>
          {group.items.map(thread => <div key={thread.id} className={`recent-row ${selected === thread.id ? "is-current" : ""}`}>
            <Link to={`/knowledge/chat?thread=${thread.id}`} title={thread.title} aria-current={selected === thread.id ? "page" : undefined} onClick={onClose}>{thread.title}</Link>
            <button className="recent-delete" type="button" aria-label={`Xóa ${thread.title}`} title="Xóa" onClick={() => void removeThread(thread.id, thread.title)}><Trash size={14} /></button>
          </div>)}
        </section>)}
        {hasMore && <button className="recents-more" type="button" onClick={() => void loadMore().catch(() => setActionError("Chưa tải thêm được lịch sử."))}>Xem thêm</button>}
      </nav>
      <div className="chat-scope">
        <p className="chat-scope__title"><ShieldCheck size={15} aria-hidden="true" />Phạm vi tra cứu{school && <span>{school}</span>}</p>
        <p>{scopeByRole[role]}</p>
        <details>
          <summary>Quyền riêng tư và giới hạn</summary>
          <p>Trợ lý không cung cấp thông tin cá nhân như email, số điện thoại hay CCCD, và nhận tối đa 10 câu hỏi mỗi phút cho mỗi tài khoản.</p>
          <p>Câu hỏi, lịch sử gần đây và đoạn tài liệu liên quan được gửi tới OpenAI. Hội thoại lưu riêng theo tài khoản; bạn có thể xóa bất cứ lúc nào.</p>
        </details>
      </div>
    </aside>
    {confirmationDialog && createPortal(confirmationDialog, document.body)}
  </>;
}
