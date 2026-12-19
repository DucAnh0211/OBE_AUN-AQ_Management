import { useCallback, useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { registrationApi } from "../api/registration";
import { DomainEyebrow, domainPage } from "../components/Domain";
import { AttemptChip, GradeStatusChip, LetterChip, ResultChip } from "../components/StatusChip";
import { Capacity, SummaryCard } from "../components/SummaryCard";
import { componentKinds } from "../types/academics";
import type { MyCourseOffering, MyCourseOfferingDetail, RegistrationOffering } from "../types/registration";
import { LecturerList } from "./OfferingPages";
import { ErrorMessage, Notice, message, score } from "./academicUi";
import "./academics.css";

const kindLabel = (kind: string) => componentKinds.find(k => k.value === kind)?.label ?? kind;

/**
 * Sinh viên tự đăng ký lớp học phần thuộc CTĐT được gán (khi phòng đào tạo mở đăng ký) và theo dõi các lớp đã đăng ký.
 * Nhà trường không thêm sinh viên vào lớp thay sinh viên.
 */
export function MyCoursesPage() {
  const [mine, setMine] = useState<MyCourseOffering[] | null>(null); const [open, setOpen] = useState<RegistrationOffering[] | null>(null);
  const [search, setSearch] = useState(""); const [busy, setBusy] = useState<number | null>(null);
  const [error, setError] = useState(""); const [notice, setNotice] = useState("");
  const loadMine = useCallback(async () => { try { setMine(await registrationApi.mine()); } catch (e) { setError(message(e)); } }, []);
  const loadOpen = useCallback(async () => { try { setOpen(await registrationApi.open(search)); } catch (e) { setError(message(e)); } }, [search]);
  useEffect(() => { void loadMine(); }, [loadMine]);
  useEffect(() => { const t = setTimeout(() => void loadOpen(), 250); return () => clearTimeout(t); }, [loadOpen]);

  async function act(offeringId: number, action: "register" | "cancel", label: string) {
    if (action === "cancel" && !window.confirm(`Hủy đăng ký lớp ${label}?`)) return;
    setBusy(offeringId); setError(""); setNotice("");
    try {
      setMine(await (action === "register" ? registrationApi.register(offeringId) : registrationApi.cancel(offeringId)));
      setNotice(action === "register" ? `Đã đăng ký lớp ${label}.` : `Đã hủy đăng ký lớp ${label}.`);
      await loadOpen();
    } catch (e) { setError(message(e)); } finally { setBusy(null); }
  }

  return <section className={domainPage("teaching", "academic-page")}>
    <div className="admin-heading"><div><DomainEyebrow domain="teaching" detail="Đăng ký học phần" /><h1>Lớp học phần của tôi</h1>
      <p>Tự đăng ký lớp học phần thuộc chương trình đào tạo của bạn khi phòng đào tạo mở đăng ký. Sau khi đăng ký, bạn theo dõi được cơ cấu điểm, CLO/PLO và kết quả của lớp.</p></div></div>
    <ErrorMessage value={error} /><Notice value={notice} />

    <h2>Đã đăng ký</h2>
    {!mine ? <p role="status">Đang tải…</p> : !mine.length ? <p className="empty-state">Bạn chưa đăng ký lớp học phần nào.</p>
      : <div className="data-table-wrap"><table className="data-table"><thead><tr><th>Mã lớp HP</th><th>Học phần</th><th>Học kỳ · Nhóm</th><th>Giảng viên</th><th>Lần học</th><th>Sổ điểm</th>
        <th className="align-right">Điểm HP</th><th>Điểm chữ</th><th>Kết quả</th><th><span className="sr-only">Thao tác</span></th></tr></thead>
        <tbody>{mine.map(m => { const o = m.offering; const detail = `/me/offerings/${o.id}`; return <tr key={o.id}>
          <td><Link className="table-link" to={detail}><strong>{o.code}</strong></Link></td>
          <td><Link className="table-link" to={detail}>{o.subjectName}</Link><br /><small className="muted-inline">{o.subjectCode} · {o.credits} TC</small></td>
          <td>{o.academicPeriod}<br /><small className="muted-inline">{o.groupName}</small></td><td><LecturerList offering={o} /></td>
          <td><AttemptChip kind={m.attemptKind} /></td><td><GradeStatusChip status={o.gradeStatus} /></td>
          <td className="align-right">{m.published ? score(m.finalScore) : <span className="muted-inline">Chưa công bố</span>}</td>
          <td><LetterChip letter={m.letterGrade} /></td><td><ResultChip passed={m.passed} letter={m.letterGrade} /></td>
          <td><div className="row-actions"><Link className="button button--secondary button--small" to={detail}>Chi tiết</Link>
            {m.canCancel && <button className="button button--ghost button--small" disabled={busy === o.id} onClick={() => void act(o.id, "cancel", o.code)}>Hủy đăng ký</button>}</div></td>
        </tr>; })}</tbody></table></div>}

    <div className="toolbar academic-roster-toolbar"><h2>Đang mở đăng ký</h2>
      <input aria-label="Tìm lớp học phần đang mở" placeholder="Mã lớp HP, mã hoặc tên học phần" value={search} onChange={e => setSearch(e.target.value)} /></div>
    {!open ? <p role="status">Đang tải…</p> : !open.length
      ? <p className="empty-state">Không có lớp học phần nào đang mở đăng ký cho chương trình đào tạo của bạn. Nếu bạn chưa được gán CTĐT, hãy liên hệ phòng đào tạo.</p>
      : <div className="data-table-wrap"><table className="data-table"><thead><tr><th>Mã lớp HP</th><th>Học phần</th><th>CTĐT</th><th>Học kỳ · Nhóm</th><th>Giảng viên</th><th>Sĩ số</th><th><span className="sr-only">Thao tác</span></th></tr></thead>
        <tbody>{open.map(r => { const o = r.offering; return <tr key={o.id}>
          <td><strong>{o.code}</strong></td><td>{o.subjectName}<br /><small className="muted-inline">{o.subjectCode} · {o.credits} TC</small></td>
          <td>{r.programName}</td><td>{o.academicPeriod}<br /><small className="muted-inline">{o.groupName}</small></td><td><LecturerList offering={o} /></td>
          <td><Capacity count={o.studentCount} capacity={o.capacity} /></td>
          <td className="align-right">{r.registered ? <span className="muted-inline">Đã đăng ký</span>
            : <button className="button button--primary button--small" disabled={r.full || busy === o.id} onClick={() => void act(o.id, "register", o.code)}>{r.full ? "Đã đủ chỗ" : "Đăng ký"}</button>}</td>
        </tr>; })}</tbody></table></div>}
  </section>;
}

/** Thông tin một lớp học phần đã đăng ký: giảng viên, cơ cấu điểm, CLO → PLO và điểm từng đầu điểm khi đã công bố. */
export function MyCourseDetailPage() {
  const offeringId = Number(useParams().offeringId);
  const [data, setData] = useState<MyCourseOfferingDetail | null>(null); const [error, setError] = useState("");
  useEffect(() => { let active = true; setData(null); setError("");
    void registrationApi.detail(offeringId).then(r => { if (active) setData(r); }).catch(e => { if (active) setError(message(e)); });
    return () => { active = false; }; }, [offeringId]);
  const m = data?.summary; const o = m?.offering;
  return <section className={domainPage("assessment", "academic-page")}>
    <div className="breadcrumbs"><Link to="/me/offerings">Lớp học phần của tôi</Link><span>/</span><span>{o?.code ?? "…"}</span></div>
    <div className="admin-heading"><div><DomainEyebrow domain="assessment" detail={o ? `${o.subjectCode} · ${o.credits} tín chỉ` : undefined} /><h1>{o?.subjectName ?? "Lớp học phần"}</h1></div></div>
    <ErrorMessage value={error} />
    {!data || !m || !o ? !error && <p role="status">Đang tải…</p> : <>
      <SummaryCard label="Thông tin lớp học phần" items={[["Mã lớp HP", o.code], ["Học kỳ · Nhóm", `${o.academicPeriod} · ${o.groupName}`], ["Giảng viên", <LecturerList key="l" offering={o} />],
        ["Sổ điểm", <GradeStatusChip key="g" status={o.gradeStatus} />], ["Lần học", <AttemptChip key="a" kind={m.attemptKind} />],
        ["Kết quả", m.published ? <span key="r">{score(m.finalScore)} · <LetterChip letter={m.letterGrade} /> · <ResultChip passed={m.passed} letter={m.letterGrade} /></span> : "Chưa công bố"]]} />

      <h2>Cơ cấu điểm</h2>
      {!data.scheme.components.length ? <p className="empty-state">Học phần chưa có cơ cấu điểm.</p>
        : <div className="data-table-wrap"><table className="data-table"><thead><tr><th>Đầu điểm</th><th>Loại</th><th className="align-right">Trọng số</th><th className="align-right">Thang điểm</th><th>CLO được đánh giá</th>
          <th className="align-right">Điểm của bạn</th></tr></thead>
          <tbody>{data.scheme.components.map(c => <tr key={c.code}><td><strong>{c.code}</strong> · {c.name}</td><td>{kindLabel(c.kind)}</td>
            <td className="align-right">{score(c.weight)}%</td><td className="align-right">{score(c.maxScore)}</td>
            <td>{Object.keys(c.clos ?? {}).join(", ") || "—"}</td>
            <td className="align-right">{data.scores ? score(data.scores[c.code]) : <span className="muted-inline">Chưa công bố</span>}</td></tr>)}</tbody></table></div>}

      <h2>Chuẩn đầu ra học phần (CLO)</h2>
      {!data.clos.length ? <p className="empty-state">Học phần chưa khai báo CLO.</p>
        : <div className="data-table-wrap"><table className="data-table"><thead><tr><th>CLO</th><th>Nội dung</th><th>Đóng góp cho PLO</th></tr></thead>
          <tbody>{data.clos.map(c => <tr key={c.code}><td><strong>{c.code}</strong></td><td>{c.statement}</td><td>{c.plos.join(", ") || "—"}</td></tr>)}</tbody></table></div>}
      <p className="academic-notice">Điểm từng đầu điểm và điểm học phần hiển thị sau khi phòng đào tạo công bố. Hỏi trợ lý để được gợi ý kế hoạch học tập đạt các CLO/PLO trên.</p>
    </>}
  </section>;
}
