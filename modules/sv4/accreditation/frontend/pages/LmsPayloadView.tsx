import { type ReactNode, useMemo } from "react";
import { componentKinds } from "../../../../common/curriculum/frontend/types/academics";
import { formatDate } from "../../../../../apps/web/src/curriculum/ui";
import type { LmsAggregateRow, LmsCourseScheme, LmsPayload } from "../types";
import { lmsLabels } from "./dossier-ui";

// The frozen academic data of an LMS evidence as tables a lecturer can read, instead of its JSON. The JSON stays
// one click away for checking it against the SHA-256 of the record.

const number = (value: number | null | undefined, digits = 2) =>
  value === null || value === undefined ? "—" : value.toLocaleString("vi-VN", { maximumFractionDigits: digits });
const percent = (value: number | null | undefined) => value === null || value === undefined ? "—" : `${number(value, 1)}%`;
const outcomeLabels: Record<string, string> = {
  official: "Chính thức", preview: "Xem trước", partial: "Chưa đầy đủ", achieved: "Đạt", not_achieved: "Chưa đạt",
  insufficient_data: "Thiếu dữ liệu", excluded: "Không tính", no_data: "Chưa có dữ liệu",
};
const kindLabel = (kind: string) => componentKinds.find((k) => k.value === kind)?.label ?? kind;
const course = (code: string | null, name?: string) => [code, name].filter(Boolean).join(" · ") || "—";

function Table({ head, children, caption }: { head: ReactNode[]; children: ReactNode; caption?: string }) {
  return <div className="data-table-wrap"><table className="data-table dossier-lms-table">
    {caption && <caption>{caption}</caption>}
    <thead><tr>{head.map((h, i) => <th key={i}>{h}</th>)}</tr></thead>
    <tbody>{children}</tbody>
  </table></div>;
}

// Only the schema this page knows is drawn as tables; anything else is shown as JSON.
function asPayload(payload: unknown): LmsPayload | null {
  if (!payload || typeof payload !== "object") return null;
  const value = payload as Partial<LmsPayload>;
  return typeof value.source === "string" && value.source in lmsLabels && value.schema === "lms-evidence/1" && value.program ? value as LmsPayload : null;
}

export function LmsPayloadView({ payload }: { payload: unknown }) {
  const data = asPayload(payload);
  return <div className="dossier-lms">
    {data && <p className="dossier-lms__program">
      {lmsLabels[data.source]} · CTĐT <strong>{data.program.code}</strong> {data.program.name} · phiên bản {data.program.versionCode}
      {"snapshot" in data && data.snapshot && <> · snapshot ngày {formatDate(data.snapshot.createdAt)}</>}
    </p>}
    {data ? <Body data={data} /> : <p className="muted-text">Không nhận ra dạng dữ liệu này; xem JSON gốc bên dưới.</p>}
    <details className="dossier-lms__raw" open={!data}>
      <summary>Xem JSON gốc (để kiểm chứng)</summary>
      <pre className="dossier-payload">{JSON.stringify(payload, null, 2)}</pre>
    </details>
  </div>;
}

function Body({ data }: { data: LmsPayload }) {
  switch (data.source) {
    case "plo_catalog":
      return <Table head={["Mã PLO", "Nội dung", "Mức"]}>
        {data.plos.map((p) => <tr key={p.code}><td className="dossier-lms__code">{p.code}</td><td className="dossier-lms__text">{p.statement}</td><td>{p.levelCode ?? "—"}</td></tr>)}
      </Table>;
    case "course_list":
      return <>
        <p className="muted-text">{data.courses.length} học phần · tổng {number(data.totalCredits)} tín chỉ</p>
        <Table head={["Mã HP", "Tên học phần", "Tín chỉ", "Học kỳ", "Tính GPA"]}>
          {data.courses.map((c) => <tr key={c.id}><td className="dossier-lms__code">{c.code ?? "—"}</td><td>{c.name}</td>
            <td className="align-right">{c.credits}</td><td>{c.semester ?? "—"}</td><td>{c.countsTowardGpa ? "Có" : "Không"}</td></tr>)}
        </Table>
      </>;
    case "clo_plo_matrix": return <CloPloMatrix data={data} />;
    // A few courses are shown opened; a long list stays folded to one line per course.
    case "assessment_scheme": return <>{data.courses.map((c, i) => <CourseSchemeView key={`${c.courseCode}-${i}`} scheme={c} open={data.courses.length <= 3} />)}</>;
    case "outcome_snapshot":
      return <>
        <h3 className="dossier-lms__title">Chuẩn đầu ra chương trình (PLO)</h3>
        <Aggregates rows={data.plos} />
        <h3 className="dossier-lms__title">Chuẩn đầu ra học phần (CLO)</h3>
        <Aggregates rows={data.clos} byCourse />
        {data.issues.length > 0 && <>
          <h3 className="dossier-lms__title">Vấn đề dữ liệu ({data.issues.length})</h3>
          <ul className="dossier-lms__issues">{data.issues.map((issue, i) => <li key={i}><code>{issue.code}</code> {issue.message}</li>)}</ul>
        </>}
      </>;
    case "gpa_summary":
      return <>
        {data.scopeNote.length > 0 && <p className="muted-text">{data.scopeNote.join(" · ")}</p>}
        <Table head={["Kỳ", "Số SV", "Có GPA kỳ", "GPA kỳ TB", "GPA kỳ thấp nhất", "GPA kỳ cao nhất", "Có GPA tích lũy", "GPA tích lũy TB"]}>
          {data.periods.map((p) => <tr key={p.period}><td className="dossier-lms__code">{p.period}</td><td className="align-right">{p.students}</td>
            <td className="align-right">{p.withSemesterGpa}</td><td className="align-right">{number(p.meanSemesterGpa)}</td>
            <td className="align-right">{number(p.minSemesterGpa)}</td><td className="align-right">{number(p.maxSemesterGpa)}</td>
            <td className="align-right">{p.withCumulativeGpa}</td><td className="align-right">{number(p.meanCumulativeGpa)}</td></tr>)}
        </Table>
      </>;
    default:
      return null;
  }
}

// Courses down, PLOs across; a cell holds the contribution level (and progression) of the course to that PLO.
function CloPloMatrix({ data }: { data: Extract<LmsPayload, { source: "clo_plo_matrix" }> }) {
  const { courses, cells, clos } = useMemo(() => {
    const courses: { key: string; code: string | null; name: string }[] = [];
    const cells = new Map<string, string>();
    for (const row of data.coursePlo) {
      const key = row.courseCode ?? row.courseName;
      if (!courses.some((c) => c.key === key)) courses.push({ key, code: row.courseCode, name: row.courseName });
      cells.set(`${key}|${row.ploCode}`, [row.weightCode, row.progressionCode].filter(Boolean).join(" / "));
    }
    const clos = new Map<string, Map<string, string[]>>();
    for (const row of data.cloPlo) {
      const key = row.courseCode ?? "—";
      const byClo = clos.get(key) ?? new Map<string, string[]>();
      byClo.set(row.cloCode, [...(byClo.get(row.cloCode) ?? []), row.ploCode]);
      clos.set(key, byClo);
    }
    return { courses, cells, clos };
  }, [data]);

  return <>
    <h3 className="dossier-lms__title">Học phần – PLO</h3>
    {courses.length === 0 ? <p className="muted-text">Chưa có học phần nào gắn PLO.</p>
      : <Table head={["Học phần", ...data.plos]}>
        {courses.map((c) => <tr key={c.key}><td className="dossier-lms__course">{course(c.code, c.name)}</td>
          {data.plos.map((plo) => <td key={plo} className="dossier-lms__cell">{cells.get(`${c.key}|${plo}`) ?? ""}</td>)}</tr>)}
      </Table>}
    <p className="muted-text">Ô ghi mức đóng góp / mức tiến trình của học phần cho PLO; ô trống là không đóng góp.</p>
    <h3 className="dossier-lms__title">CLO – PLO theo học phần</h3>
    {clos.size === 0 ? <p className="muted-text">Chưa có CLO nào gắn PLO.</p>
      : <Table head={["Học phần", "CLO", "Gắn với PLO"]}>
        {[...clos.entries()].map(([code, byClo]) => [...byClo.entries()].map(([clo, plos], i) =>
          <tr key={`${code}-${clo}`}><td className="dossier-lms__code">{i === 0 ? code : ""}</td><td>{clo}</td><td>{plos.join(", ")}</td></tr>))}
      </Table>}
    {data.closWithoutPlo.length > 0 && <p className="dossier-note">CLO chưa gắn PLO ({data.closWithoutPlo.length}): {data.closWithoutPlo.join(", ")}</p>}
  </>;
}

function CourseSchemeView({ scheme, open }: { scheme: LmsCourseScheme; open: boolean }) {
  const title = course(scheme.courseCode, scheme.courseName);
  const off = scheme.components.length > 0 && Math.abs(scheme.totalWeight - 100) > 0.001;
  return <details className="dossier-lms__course-scheme" open={open}>
    <summary><strong>{title}</strong>
      <span className="muted-text"> · {scheme.components.length ? `${scheme.components.length} đầu điểm, tổng ${number(scheme.totalWeight)}%` : "chưa có cơ cấu đánh giá"}
        {scheme.locked ? " · đã khóa" : ""}{scheme.unassessedClos.length ? ` · ${scheme.unassessedClos.length} CLO chưa được đánh giá` : ""}</span></summary>
    {scheme.components.length > 0 && <Table head={["Mã", "Đầu điểm", "Loại", "Trọng số", "Điểm tối đa", "CLO (% đóng góp)"]}>
      {scheme.components.map((c) => <tr key={c.code}><td className="dossier-lms__code">{c.code}</td><td>{c.name}</td><td>{kindLabel(c.kind)}</td>
        <td className="align-right">{number(c.weight)}%</td><td className="align-right">{number(c.maxScore)}</td>
        <td>{c.clos.length ? c.clos.map((k) => `${k.cloCode} ${number(k.percent)}%`).join(", ") : "—"}</td></tr>)}
    </Table>}
    {off && <p className="dossier-note">Tổng trọng số là {number(scheme.totalWeight)}%, chưa bằng 100%.</p>}
    {scheme.unassessedClos.length > 0 && <p className="dossier-note">CLO chưa có đầu điểm đánh giá: {scheme.unassessedClos.join(", ")}</p>}
  </details>;
}

function Aggregates({ rows, byCourse = false }: { rows: LmsAggregateRow[]; byCourse?: boolean }) {
  if (rows.length === 0) return <p className="muted-text">Không có dữ liệu.</p>;
  return <Table head={[...(byCourse ? ["Học phần"] : []), "Chuẩn", "Đạt / được tính", "Tỷ lệ đạt", "Bao phủ dữ liệu", "Điểm TB", "Thiếu / loại", "Kết luận"]}>
    {rows.map((r, i) => <tr key={`${r.courseCode}-${r.code}-${i}`}>
      {byCourse && <td className="dossier-lms__code">{i === 0 || rows[i - 1].courseCode !== r.courseCode ? r.courseCode ?? "—" : ""}</td>}
      <td className="dossier-lms__code">{r.code}</td>
      <td className="align-right">{r.achieved}/{r.evaluated}</td>
      <td><span className="dossier-lms__rate"><meter min={0} max={100} value={r.achievementRate ?? 0} aria-hidden="true" />{percent(r.achievementRate)}</span></td>
      <td>{percent(r.dataCoverageRate)} <small className="muted-text">({r.evaluated}/{r.eligible})</small></td>
      <td className="align-right">{number(r.meanScore)}</td>
      <td className="align-right">{r.missing} / {r.excluded}</td>
      <td>{outcomeLabels[r.status] ?? r.status}</td>
    </tr>)}
  </Table>;
}
