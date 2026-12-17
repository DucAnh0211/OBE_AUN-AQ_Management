import { useCallback, useEffect, useState, type FormEvent } from "react";
import { Link, useParams } from "react-router-dom";
import { directoryApi } from "../api/directory";
import { AcademicDialog } from "../components/AcademicDialog";
import type { PagedResult } from "../types";
import { studentStatusLabels, type Account, type Student, type StudentStatus, type Transcript } from "../types/directory";
import { DomainEyebrow, domainPage } from "../components/Domain";
import { RowMenu } from "../components/RowMenu";
import { AttemptChip, Chip, LetterChip, ResultChip, StudentStatusChip } from "../components/StatusChip";
import { SummaryCard } from "../components/SummaryCard";
import { UniversityNav } from "../components/VersionNav";
import { ErrorMessage, Notice, Pager, message, score } from "./academicUi";
import "./academics.css";

function StudentDialog({ universityId, student, onClose, onSaved }: { universityId: number; student: Student; onClose: () => void; onSaved: (s: Student) => void }) {
  const [fullName, setFullName] = useState(student.fullName); const [cohort, setCohort] = useState(student.cohortCode ?? ""); const [status, setStatus] = useState<StudentStatus>(student.status);
  const [account, setAccount] = useState(student.userId ? String(student.userId) : ""); const [query, setQuery] = useState(""); const [accounts, setAccounts] = useState<Account[]>([]);
  const [busy, setBusy] = useState(false); const [error, setError] = useState("");
  useEffect(() => { let active = true; const t = setTimeout(() => { void directoryApi.studentAccounts(query).then(r => { if (active) setAccounts(r); }).catch(() => {}); }, 200); return () => { active = false; clearTimeout(t); }; }, [query]);
  async function save(e: FormEvent) {
    e.preventDefault(); setBusy(true); setError("");
    try { onSaved(await directoryApi.updateStudent(universityId, student.id, { fullName, cohortCode: cohort.trim() || null, status, userId: account ? Number(account) : null })); }
    catch (e) { setError(message(e)); } finally { setBusy(false); }
  }
  return <AcademicDialog title={`Hồ sơ sinh viên ${student.studentCode}`} onClose={busy ? () => {} : onClose}><form className="admin-form" onSubmit={e => void save(e)}><ErrorMessage value={error} />
    <label>Họ và tên<input required minLength={2} maxLength={200} value={fullName} disabled={busy} onChange={e => setFullName(e.target.value)} /></label>
    <div className="academic-form-row"><label>Khóa<input maxLength={20} value={cohort} disabled={busy} onChange={e => setCohort(e.target.value.toUpperCase())} /></label>
      <label>Tình trạng học tập<select value={status} disabled={busy} onChange={e => setStatus(e.target.value as StudentStatus)}>{(Object.keys(studentStatusLabels) as StudentStatus[]).map(s => <option key={s} value={s}>{studentStatusLabels[s]}</option>)}</select></label></div>
    <div className="academic-form-row"><label>Tìm tài khoản sinh viên<input type="search" placeholder="Họ tên hoặc email" value={query} disabled={busy} onChange={e => setQuery(e.target.value)} /></label>
      <label>Tài khoản đăng nhập<select value={account} disabled={busy} onChange={e => setAccount(e.target.value)}><option value="">Chưa liên kết</option>{account && !accounts.some(a => String(a.id) === account) && <option value={account}>ID {account}</option>}{accounts.map(a => <option key={a.id} value={a.id}>{a.fullName} · {a.email}</option>)}</select></label></div>
    <p>Sinh viên không ở trạng thái “Đang học” sẽ không đăng ký được lớp học phần mới. Tài khoản liên kết dùng để sinh viên tự đăng ký lớp học phần và xem bảng điểm đã công bố.</p>
    <div className="dialog__actions"><button className="button button--primary" disabled={busy}>{busy ? "Đang lưu…" : "Lưu hồ sơ"}</button></div></form></AcademicDialog>;
}

function StudentTable({ rows, universityId, isAdmin, onEdit }: { rows: Student[]; universityId: number; isAdmin: boolean; onEdit: (s: Student) => void }) {
  return <div className="data-table-wrap"><table className="data-table"><thead><tr><th>MSSV</th><th>Họ tên</th><th>Khóa</th><th>Tình trạng</th><th>Tài khoản</th><th><span className="sr-only">Thao tác</span></th></tr></thead>
    <tbody>{rows.map(s => { const transcript = `/curriculum/universities/${universityId}/students/${s.id}/transcript`; return <tr key={s.id}><td>{s.studentCode}</td><td><Link className="table-link" to={transcript}>{s.fullName}</Link></td>
      <td>{s.cohortCode ?? "—"}</td><td><StudentStatusChip status={s.status} /></td><td>{s.userId ? "Đã liên kết" : <span className="muted-inline">—</span>}</td>
      <td><div className="row-actions"><Link className="button button--small button--secondary" to={transcript}>Bảng điểm</Link>
        {isAdmin && <RowMenu label={`Thao tác khác cho ${s.studentCode}`} items={[{ label: "Sửa hồ sơ sinh viên", onSelect: () => onEdit(s) }]} />}</div></td></tr>; })}</tbody></table></div>;
}

/** Danh bạ sinh viên toàn trường (phòng đào tạo). */
export function StudentDirectoryPage() {
  const universityId = Number(useParams().universityId);
  const [rows, setRows] = useState<PagedResult<Student> | null>(null); const [page, setPage] = useState(1); const [search, setSearch] = useState("");
  const [error, setError] = useState(""); const [notice, setNotice] = useState(""); const [editing, setEditing] = useState<Student | null>(null);
  const load = useCallback(async () => { setError(""); try { setRows(await directoryApi.students(universityId, page, search)); } catch (e) { setError(message(e)); } }, [universityId, page, search]);
  useEffect(() => { void load(); }, [load]);
  return <section className={domainPage("teaching", "academic-page")}><div className="breadcrumbs"><Link to="/curriculum">Trường đại học</Link><span>/</span><Link to={`/curriculum/universities/${universityId}`}>Trường</Link><span>/</span><span>Sinh viên</span></div>
    <div className="admin-heading"><div><DomainEyebrow domain="teaching" detail="Hồ sơ người học" /><h1>Sinh viên</h1><p>MSSV là duy nhất trong trường. Hồ sơ được tạo cùng tài khoản sinh viên, gồm khóa, tình trạng học tập và tài khoản đăng nhập.</p></div></div>
    <UniversityNav universityId={universityId} isAdmin />
    <ErrorMessage value={error} /><Notice value={notice} />
    <div className="toolbar"><input aria-label="Tìm sinh viên" placeholder="Tìm MSSV hoặc họ tên" value={search} onChange={e => { setSearch(e.target.value); setPage(1); }} /></div>
    {!rows ? !error && <p role="status">Đang tải…</p> : !rows.items.length ? <p className="empty-state">Chưa có sinh viên.</p> : <><StudentTable rows={rows.items} universityId={universityId} isAdmin onEdit={setEditing} />
      <Pager page={page} totalPages={rows.totalPages} label={`${rows.totalItems} sinh viên`} onPage={setPage} /></>}
    {editing && <StudentDialog universityId={universityId} student={editing} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); setNotice("Đã lưu hồ sơ sinh viên."); void load(); }} />}
  </section>;
}

const classificationTone = (label: string | null) => label === "Xuất sắc" || label === "Giỏi" ? "pass" : label === "Khá" ? "attempt-improve" : label === "Trung bình" ? "grade-submitted" : label ? "fail" : "grade-draft";
function TranscriptView({ data }: { data: Transcript }) {
  const s = data.student;
  return <>
    <SummaryCard label="Sinh viên" items={[["Sinh viên", <strong key="s">{s.studentCode} · {s.fullName}</strong>], ["Khóa", s.cohortCode ?? "—"], ["Tình trạng", <StudentStatusChip key="t" status={s.status} />]]} />
    <div className="transcript-summary">
      <div className="is-key"><span>GPA tích lũy (hệ 4)</span><strong>{score(data.cumulative.gpa)}</strong></div>
      <div><span>Tín chỉ tích lũy</span><strong>{data.cumulative.earnedCredits}</strong></div>
      <div><span>Tín chỉ tính GPA</span><strong>{data.cumulative.gpaCredits}</strong></div>
      <div><span>Xếp loại</span><strong>{data.classification ? <Chip tone={classificationTone(data.classification)}>{data.classification}</Chip> : "—"}</strong></div>
    </div>
    <p className="muted-inline">Chỉ gồm điểm đã công bố. Học lại/cải thiện: điểm tích lũy lấy {data.retakePolicy === "highest" ? "lần có điểm cao nhất" : "lần học gần nhất"}; học phần điều kiện (GDTC, GDQP-AN) không tính vào GPA.</p>
    {!data.semesters.length && <p className="empty-state">Chưa có điểm học phần đã công bố.</p>}
    {data.semesters.map(sem => <section key={sem.period} className="transcript-semester" aria-label={`Học kỳ ${sem.period}`}>
      <header><h2>{sem.period}</h2><span>GPA học kỳ <strong>{score(sem.summary.gpa)}</strong> · {sem.summary.gpaCredits} TC tính GPA · {sem.summary.earnedCredits} TC đạt</span></header>
      <div className="data-table-wrap"><table className="data-table"><thead><tr><th>Mã HP</th><th>Học phần</th><th className="align-right">TC</th><th>Lớp HP</th><th>Lần học</th><th className="align-right">Điểm HP</th><th>Điểm chữ</th><th className="align-right">Hệ 4</th><th>Kết quả</th></tr></thead>
        <tbody>{sem.rows.map(r => <tr key={r.offeringCode} className={r.countedInCumulative ? "" : "transcript-row--superseded"}><td>{r.courseCode}</td>
          <td>{r.courseName}{!r.countsTowardGpa && <> <Chip tone="grade-draft" dot={false}>Không tính GPA</Chip></>}{!r.countedInCumulative && <> <Chip tone="grade-draft" dot={false} title="Lần học khác của học phần này được dùng cho điểm tích lũy">Không tính tích lũy</Chip></>}</td>
          <td className="align-right">{r.credits}</td><td>{r.offeringCode}</td><td><AttemptChip kind={r.attemptKind} /></td><td className="align-right">{score(r.finalScore)}</td><td><LetterChip letter={r.letterGrade} /></td><td className="align-right">{score(r.gradePoint)}</td>
          <td><ResultChip passed={r.passed} letter={r.letterGrade} /></td></tr>)}</tbody></table></div>
    </section>)}
  </>;
}

export function TranscriptPage() {
  const { universityId: u, studentId: s } = useParams(); const universityId = Number(u), studentId = Number(s);
  const [data, setData] = useState<Transcript | null>(null); const [error, setError] = useState("");
  useEffect(() => { let active = true; void directoryApi.transcript(universityId, studentId).then(r => { if (active) setData(r); }).catch(e => { if (active) setError(message(e)); }); return () => { active = false; }; }, [universityId, studentId]);
  return <section className={domainPage("assessment", "academic-page")}><div className="breadcrumbs"><Link to={`/curriculum/universities/${universityId}/students`}>Sinh viên</Link><span>/</span><span>Bảng điểm</span></div>
    <div className="admin-heading"><div><DomainEyebrow domain="assessment" detail="Kết quả học tập" /><h1>Bảng điểm sinh viên</h1></div></div><ErrorMessage value={error} />{data ? <TranscriptView data={data} /> : !error && <p role="status">Đang tải…</p>}</section>;
}

export function MyTranscriptPage() {
  const [data, setData] = useState<Transcript | null>(null); const [error, setError] = useState("");
  useEffect(() => { let active = true; void directoryApi.myTranscript().then(r => { if (active) setData(r); }).catch(e => { if (active) setError(message(e)); }); return () => { active = false; }; }, []);
  return <section className={domainPage("assessment", "academic-page")}><div className="admin-heading"><div><DomainEyebrow domain="assessment" detail="Kết quả học tập" /><h1>Bảng điểm của tôi</h1></div></div><ErrorMessage value={error} />{data ? <TranscriptView data={data} /> : !error && <p role="status">Đang tải…</p>}</section>;
}
