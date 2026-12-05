import "./dossier.css";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, NavLink, Route, Routes, useParams } from "react-router-dom";
import { useAuth } from "../../../../../apps/web/src/auth/AuthContext";
import { Alert, errorInfo, formatDay, LoadingState, PageHeader } from "../../../../../apps/web/src/curriculum/ui";
import { DomainEyebrow, domainPage } from "../../../../common/curriculum/frontend/components/Domain";
import { dossierApi } from "../api";
import type { GapReport } from "../types";
import { DossierContext, type DossierContextValue } from "./dossier-ui";
import { EvidenceView } from "./EvidenceView";
import { GapMatrixView } from "./GapMatrixView";
import { MissingEvidenceView } from "./MissingEvidenceView";
import { RequirementView } from "./RequirementView";
import { SarView } from "./SarView";

const roundLabels = { in_progress: "Đang tự đánh giá", self_assessed: "Đã tự đánh giá", accredited: "Đã kiểm định", not_met: "Chưa đạt" } as const;

// Hồ sơ kiểm định of one programme accreditation round (UC19–UC24): matrix, SAR claims, evidence store.
export function DossierPage() {
  const { user } = useAuth();
  const id = Number(useParams().accreditationId);
  const [report, setReport] = useState<GapReport | null>(null);
  const [error, setError] = useState("");

  const reload = useCallback(async () => {
    try { setReport(await dossierApi.gap(id)); setError(""); }
    catch (caught) { setError(errorInfo(caught).message); }
  }, [id]);

  useEffect(() => { setReport(null); void reload(); }, [reload]);

  const canWrite = user?.role === "admin" || user?.role === "school_admin";
  const context = useMemo<DossierContextValue | null>(() => report ? { id, report, canWrite, reload } : null, [id, report, canWrite, reload]);
  const base = `/accreditation/rounds/${id}`;

  if (!Number.isInteger(id) || id < 1) return <section className={domainPage("accreditation")}><Alert message="Mã đợt kiểm định không hợp lệ." /></section>;

  return (
    <section className={domainPage("accreditation")}>
      <div className="breadcrumbs">
        <Link to="/accreditation">Kiểm định AUN-QA</Link><span>/</span>
        {report && <><Link to={`/curriculum/programs/${report.programId}`}>{report.programCode}</Link><span>/</span></>}
        <span>Hồ sơ kiểm định</span>
      </div>
      <PageHeader
        eyebrow={<DomainEyebrow domain="accreditation" detail={report ? `${report.frameworkCode} ${report.frameworkVersion}` : undefined} />}
        title={report ? `Hồ sơ kiểm định – ${report.programName}` : "Hồ sơ kiểm định"}
        description={report
          ? `${roundLabels[report.roundStatus]} ${report.roundStatus === "in_progress" ? "từ" : "ngày"} ${formatDay(report.assessedOn)}. Theo dõi tiêu chí AUN-QA, claim trong SAR và minh chứng.`
          : "Theo dõi tiêu chí AUN-QA, claim trong SAR và minh chứng của một đợt kiểm định."}
        after={<nav className="section-nav" aria-label="Hồ sơ kiểm định">
          <div className="section-nav__group domain--accreditation">
            <NavLink to={base} end>Ma trận tiêu chí</NavLink>
            <NavLink to={`${base}/sar`}>SAR &amp; claim</NavLink>
            <NavLink to={`${base}/evidence`}>Kho minh chứng</NavLink>
            <NavLink to={`${base}/missing`}>Cần bổ sung{report && report.summary.excerpts > 0 ? ` (${report.summary.excerpts})` : ""}</NavLink>
          </div>
        </nav>}
      />
      {error && <Alert message={error} onRetry={() => void reload()} />}
      {!context ? (!error && <LoadingState />) : <DossierContext.Provider value={context}>
        <Routes>
          <Route index element={<GapMatrixView />} />
          <Route path="sar" element={<SarView />} />
          <Route path="evidence" element={<EvidenceView />} />
          <Route path="missing" element={<MissingEvidenceView />} />
          <Route path="requirements/:requirementId" element={<RequirementView />} />
        </Routes>
      </DossierContext.Provider>}
    </section>
  );
}
