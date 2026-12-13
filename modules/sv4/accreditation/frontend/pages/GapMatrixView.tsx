import { useState } from "react";
import { Link } from "react-router-dom";
import { formatDate } from "../../../../../apps/web/src/curriculum/ui";
import type { GapRequirement, GapStatus } from "../types";
import { checkLabels, Chip, GapChip, gapLabels, readerPath, roundPath, useDossier } from "./dossier-ui";

// How completely the SAR text answers the requirement: addressed checkpoints of the rubric (reviewer verdict, else AI).
function RubricCell({ r }: { r: GapRequirement }) {
  const c = r.rubric;
  if (!c?.checkStatus) return <span className="muted-text">—</span>;
  if (c.checkStatus === "running" || c.checkStatus === "failed") return <Chip kind="check" value={c.checkStatus} label={checkLabels[c.checkStatus]} />;
  const title = [`${c.addressed} đáp ứng`, `${c.partial} một phần`, `${c.missing} thiếu`, `${c.unclear} cần người kiểm tra`, `${c.reviewed} ý đã duyệt`].join(" · ");
  return <span title={title}>{c.addressed}/{c.total}{c.partial || c.unclear
    ? <small className="muted-text"> ({[c.partial ? `${c.partial} một phần` : "", c.unclear ? `${c.unclear} ?` : ""].filter(Boolean).join(", ")})</small> : null}</span>;
}

// "3 tài liệu · 1 dữ liệu": the real evidence of a requirement in words, for readers.
function evidenceWords(r: GapRequirement) {
  const parts = [r.documents ? `${r.documents} tài liệu` : "", r.lmsData ? `${r.lmsData} dữ liệu` : ""].filter(Boolean);
  return parts.length ? parts.join(" · ") : "—";
}

const expectationLabels = { present: "Đã có", missing: "Chưa có", manual: "Cần kiểm tra" } as const;

// UC24: the 53 requirements by gap state, criterion by criterion, with the guide's expected evidence. A school
// admin sees every count of the pipeline; a lecturer sees the state, the evidence and how well the SAR answers.
export function GapMatrixView() {
  const { id, report, canWrite } = useDossier();
  const [filter, setFilter] = useState<GapStatus | "">("");
  const s = report.summary;

  return <>
    <dl className="dossier-summary">
      <div>
        <dt>Mức hoàn thiện hồ sơ</dt>
        <dd>{s.completionRate}% <small className="muted-text">({s.covered}/{s.requirements} tiêu chí đủ)</small>
          <span className="dossier-progress" aria-hidden="true"><span style={{ width: `${s.completionRate}%` }} /></span></dd>
      </div>
      <div title={gapLabels.sar_only}><dt>{gapLabels.sar_only}</dt><dd>{s.sarOnly}</dd></div>
      <div title={gapLabels.data_only}><dt>{gapLabels.data_only}</dt><dd>{s.dataOnly}</dd></div>
      <div><dt>{gapLabels.empty}</dt><dd>{s.empty}</dd></div>
      {canWrite && <div><dt>Liên kết chờ duyệt</dt><dd>{s.pendingReview}</dd></div>}
      <div title="Ý kiểm tra của rubric mà SAR đáp ứng, trên các tiêu chí đã chấm (kết luận của người duyệt, nếu không thì của AI)">
        <dt>SAR đáp ứng rubric</dt>
        <dd>{s.checkpointsTotal ? `${Math.round(100 * s.checkpointsAddressed / s.checkpointsTotal)}%` : "—"}
          <small className="muted-text"> ({s.checkpointsAddressed}/{s.checkpointsTotal} ý · {s.rubricChecked}/{s.requirements} tiêu chí đã chấm)</small></dd>
      </div>
    </dl>
    <p className="dossier-note">
      {report.sar
        ? <>Đánh giá theo SAR <strong>{report.sar.title}</strong> (tải lúc {formatDate(report.sar.createdAt)}): {canWrite
          ? `${s.claims} claim, ${s.documents} tài liệu, ${s.lmsData} dữ liệu học vụ, ${s.excerpts} trích dẫn tạm.`
          : `${s.documents} tài liệu và ${s.lmsData} bộ dữ liệu học vụ làm minh chứng.`} <Link to={readerPath(id)}>Đọc SAR</Link></>
        : <>Chưa có SAR được cắt theo mục lục, nên chưa tiêu chí nào được đánh giá "đủ".{canWrite && <> <Link to={`${roundPath(id)}/sar`}>Tải SAR lên</Link>.</>}</>}
    </p>

    <nav className="dossier-standards" aria-label="Các tiêu chuẩn">
      {report.criteria.map((c) => {
        const covered = c.requirements.filter((r) => r.status === "covered").length;
        const total = c.requirements.length;
        return <a key={c.id} href={`#criterion-${c.id}`} className="dossier-standards__item" title={`Tiêu chuẩn ${c.code}. ${c.title}`}
          onClick={(e) => { e.preventDefault(); document.getElementById(`criterion-${c.id}`)?.scrollIntoView({ block: "start", behavior: "smooth" }); }}>
          <span className="dossier-standards__code">Tiêu chuẩn {c.code}</span>
          <span className="dossier-standards__title">{c.title}</span>
          <span className="dossier-progress" aria-hidden="true"><span style={{ width: `${total ? 100 * covered / total : 0}%` }} /></span>
          <small className="muted-text">{covered}/{total} đủ minh chứng</small>
        </a>;
      })}
    </nav>

    <div className="dossier-filters">
      <label>Lọc theo tình trạng
        <select value={filter} onChange={(e) => setFilter(e.target.value as GapStatus | "")}>
          <option value="">Tất cả tiêu chí</option>
          {(Object.keys(gapLabels) as GapStatus[]).map((key) => <option key={key} value={key}>{gapLabels[key]}</option>)}
        </select>
      </label>
    </div>
    {report.criteria.map((criterion) => {
      const rows = criterion.requirements.filter((r) => !filter || r.status === filter);
      if (filter && rows.length === 0) return null;
      return <section key={criterion.id} className="dossier-criterion" aria-labelledby={`criterion-${criterion.id}`}>
        <h2 id={`criterion-${criterion.id}`} className="dossier-anchor">Tiêu chuẩn {criterion.code}. {criterion.title}</h2>
        <div className="data-table-wrap">
          <table className="data-table dossier-table">
            <thead><tr><th>Tiêu chí</th><th>Yêu cầu</th><th>Tình trạng</th>
              {canWrite ? <><th className="align-right">Claim</th><th className="align-right">Tài liệu</th>
                <th className="align-right">Dữ liệu</th><th className="align-right">Trích tạm</th><th className="align-right">Chờ duyệt</th></>
                : <th>Minh chứng</th>}
              <th className="align-right" title="Số ý kiểm tra của rubric mà SAR đáp ứng">SAR đáp ứng</th>
              <th><span className="sr-only">Đọc SAR</span></th></tr></thead>
            <tbody>{rows.map((r) => <tr key={r.id}>
              <td><Link className="dossier-code" to={`${roundPath(id)}/requirements/${r.id}`}>{r.code}</Link></td>
              <td className="dossier-statement">{r.statement}</td>
              <td><GapChip status={r.status} /></td>
              {canWrite ? <>
                <td className="align-right">{r.claims ? `${r.acceptedClaims}/${r.claims}` : "—"}</td>
                <td className="align-right">{r.documents || "—"}</td>
                <td className="align-right">{r.lmsData || "—"}</td>
                <td className="align-right">{r.excerpts || "—"}</td>
                <td className="align-right">{r.pendingReview || "—"}</td>
              </> : <td className="dossier-nowrap">{evidenceWords(r)}</td>}
              <td className="align-right"><RubricCell r={r} /></td>
              <td className="align-right">{report.sar && <Link className="dossier-nowrap" to={readerPath(id, { req: r.id })} aria-label={`Đọc SAR tiêu chí ${r.code}`}>Đọc SAR</Link>}</td>
            </tr>)}</tbody>
          </table>
        </div>
        <details>
          <summary>Minh chứng Guide AUN-QA v4.0 gợi ý cho tiêu chuẩn này ({criterion.expectations.length})</summary>
          <ul className="dossier-expectations">
            {criterion.expectations.map((e) => <li key={e.id}>
              <Chip kind="exp" value={e.status} label={expectationLabels[e.status]} />
              <span>{e.title}{e.sourcePage ? ` (tr. ${e.sourcePage})` : ""}</span>
            </li>)}
          </ul>
        </details>
      </section>;
    })}
  </>;
}
