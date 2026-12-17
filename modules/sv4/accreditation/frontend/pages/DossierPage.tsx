import "./dossier.css";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, Navigate, NavLink, Route, Routes, useParams } from "react-router-dom";
import { useAuth } from "../../../../../apps/web/src/auth/AuthContext";
import { Alert, errorInfo, formatDay, LoadingState, PageHeader } from "../../../../../apps/web/src/curriculum/ui";
import { DomainEyebrow, domainPage } from "../../../../common/curriculum/frontend/components/Domain";
import { dossierApi } from "../api";
import type { GapReport } from "../types";
import { DossierContext, type DossierContextValue, Glossary } from "./dossier-ui";
import { EvidenceView } from "./EvidenceView";
import { EvidenceViewerPage } from "./EvidenceViewerPage";
import { GapMatrixView } from "./GapMatrixView";
import { MissingEvidenceView } from "./MissingEvidenceView";
import { RequirementView } from "./RequirementView";
import { SarReaderPage } from "./SarReaderPage";
import { SarView } from "./SarView";
import { SelfAssessmentList, SelfAssessmentReportView } from "./SelfAssessmentView";

const roundLabels = { in_progress: "Đang tự đánh giá", self_assessed: "Đã tự đánh giá", accredited: "Đã kiểm định", not_met: "Chưa đạt" } as const;

// Hồ sơ kiểm định of one programme accreditation round (UC19–UC24). A school admin works on it (SAR pipeline, AI,
// evidence); a lecturer reads it: the SAR reader comes first and the tools of the pipeline stay out of the way.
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

  const missing = report && report.summary.excerpts > 0 ? ` (${report.summary.excerpts})` : "";
  const tabs = canWrite
    ? [["overview", "Tổng quan tiêu chí"], ["read", "Đọc SAR"], ["sar", "SAR & claim"], ["evidence", "Kho minh chứng"], ["missing", `Cần bổ sung${missing}`], ["ai-report", "Báo cáo AI"]]
    : [["read", "Đọc SAR"], ["overview", "Tổng quan tiêu chí"], ["evidence", "Kho minh chứng"], ["missing", `Cần bổ sung${missing}`], ["ai-report", "Báo cáo AI"]];
  const when = report ? `${roundLabels[report.roundStatus]} ${report.roundStatus === "in_progress" ? "từ" : "ngày"} ${formatDay(report.assessedOn)}.` : "";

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
          ? canWrite
            ? `${when} Theo dõi tiêu chí AUN-QA, claim trong SAR và minh chứng.`
            : `${when} Đọc báo cáo tự đánh giá (SAR) theo từng tiêu chí AUN-QA và xem minh chứng đi kèm.`
          : "Theo dõi tiêu chí AUN-QA, SAR và minh chứng của một đợt kiểm định."}
        after={<nav className="section-nav" aria-label="Hồ sơ kiểm định">
          <div className="section-nav__group domain--accreditation">
            {tabs.map(([path, label]) => <NavLink key={path} to={`${base}/${path}`}>{label}</NavLink>)}
          </div>
        </nav>}
      />
      <Glossary />
      {error && <Alert message={error} onRetry={() => void reload()} />}
      {!context ? (!error && <LoadingState />) : <DossierContext.Provider value={context}>
        <Routes>
          <Route index element={<Navigate to={canWrite ? "overview" : "read"} replace />} />
          <Route path="overview" element={<GapMatrixView />} />
          <Route path="read" element={<SarReaderPage />} />
          <Route path="sar" element={<SarView />} />
          <Route path="evidence" element={<EvidenceView />} />
          <Route path="evidence/:evidenceId" element={<EvidenceViewerPage />} />
          <Route path="missing" element={<MissingEvidenceView />} />
          <Route path="requirements/:requirementId" element={<RequirementView />} />
          <Route path="ai-report" element={<SelfAssessmentList />} />
          <Route path="ai-report/:reportId" element={<SelfAssessmentReportView />} />
        </Routes>
      </DossierContext.Provider>}
    </section>
  );
}
