import "./dossier.css";
import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useAuth } from "../../../../../apps/web/src/auth/AuthContext";
import { Alert, EmptyState, errorInfo, formatDay, LoadingState } from "../../../../../apps/web/src/curriculum/ui";
import { accreditationApi, dossierApi } from "../api";
import type { DirectoryProgram, DirectoryUniversity, ProgramAccreditation } from "../types";

type Row = { university: DirectoryUniversity; item: DirectoryProgram; rounds: ProgramAccreditation[] };
const roundLabels = { in_progress: "Đang tự đánh giá", self_assessed: "Đã tự đánh giá", accredited: "Đã kiểm định", not_met: "Chưa đạt", expired: "Hết hiệu lực" } as const;

// Entry point of the accreditation work: every programme the user may see, with its dossier or a way to start one.
export function DossierProgramsPanel() {
  const { user } = useAuth();
  const navigate = useNavigate();
  const canWrite = user?.role === "admin" || user?.role === "school_admin";
  const [rows, setRows] = useState<Row[] | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState<number | null>(null);

  const load = useCallback(async () => {
    setError("");
    try {
      const universities = (await accreditationApi.directoryUniversities(1, 100, "")).items;
      const found: Row[] = [];
      for (const university of universities) {
        const programs = (await accreditationApi.directoryPrograms(university.id, "all", 1, 100, "")).items;
        for (const item of programs) {
          const rounds = await accreditationApi.programAccreditations(item.program.id);
          found.push({ university, item, rounds: [...rounds].sort((a, b) => b.assessedOn.localeCompare(a.assessedOn) || b.id - a.id) });
        }
      }
      setRows(found);
    } catch (caught) { setError(errorInfo(caught).message); }
  }, []);

  useEffect(() => { void load(); }, [load]);

  async function start(programId: number) {
    setBusy(programId); setError("");
    try { navigate(`/accreditation/rounds/${(await dossierApi.startSelfAssessment(programId)).id}`); }
    catch (caught) { setError(errorInfo(caught).message); setBusy(null); }
  }

  const manySchools = new Set(rows?.map((r) => r.university.id)).size > 1;
  return <section className="dossier-criterion domain--accreditation" aria-labelledby="dossier-programs">
    <div className="list-toolbar"><div><strong id="dossier-programs">Hồ sơ kiểm định chương trình</strong>
      <span>Tải SAR, quản lý minh chứng và theo dõi mức đáp ứng 53 tiêu chí AUN-QA của từng CTĐT.</span></div></div>
    {error && <Alert message={error} onRetry={() => void load()} />}
    {rows === null ? <LoadingState /> : rows.length === 0 ? <EmptyState>Chưa có CTĐT nào trong phạm vi của bạn. Tạo CTĐT ở mục Trường đại học trước.</EmptyState> :
      <div className="data-table-wrap"><table className="data-table">
        <thead><tr>{manySchools && <th>Trường</th>}<th>CTĐT</th><th>Đợt gần nhất</th><th className="align-right">Hồ sơ</th></tr></thead>
        <tbody>{rows.map(({ university, item, rounds }) => {
          const latest = rounds[0];
          return <tr key={item.program.id}>
            {manySchools && <td>{university.code}</td>}
            <td><Link to={`/curriculum/programs/${item.program.id}`}>{item.program.code} · {item.program.name}</Link></td>
            <td>{latest ? `${roundLabels[latest.effectiveStatus]} · ${latest.frameworkCode} ${latest.frameworkVersion} · ${latest.status === "in_progress" ? "từ " : ""}${formatDay(latest.assessedOn)}` : "Chưa có đợt nào"}</td>
            <td><div className="table-actions">
              {latest && <Link className="button button--small button--secondary" to={`/accreditation/rounds/${latest.id}`}>Mở hồ sơ</Link>}
              {!latest && canWrite && <button className="button button--small button--primary" disabled={busy !== null} onClick={() => void start(item.program.id)}>
                {busy === item.program.id ? "Đang tạo…" : "Bắt đầu tự đánh giá"}</button>}
              {!latest && !canWrite && <span className="muted-text">Chờ admin trường tạo</span>}
            </div></td>
          </tr>;
        })}</tbody>
      </table></div>}
  </section>;
}
