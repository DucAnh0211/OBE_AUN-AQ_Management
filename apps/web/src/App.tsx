import { SchoolScope } from "./shell/SchoolScope";
import { GradeCorrectionsPage } from "./curriculum/GradeCorrectionsPage";
import { GradeGridPage } from "../../../modules/common/curriculum/frontend/pages/GradeGridPage";
import { OutcomeDashboardPage } from "../../../modules/common/curriculum/frontend/pages/OutcomeDashboardPage";
import { KnowledgeBasePage } from "./admin/KnowledgeBasePage";
import { KnowledgeChatPage } from "./knowledge/KnowledgeChatPage";
import { KnowledgeSourcePage } from "./knowledge/KnowledgeSourcePage";
import { Navigate, Route, Routes, useLocation, useParams } from "react-router-dom";
import { GraduationCap } from "@phosphor-icons/react";
import type { FrontendModuleDefinition } from "../../../shared/frontend/module";
import { AccreditationFrameworkDetailPage } from "./accreditation/AccreditationFrameworkDetailPage";
import { AccreditationFrameworksPage } from "./accreditation/AccreditationFrameworksPage";
import { DossierPage } from "../../../modules/sv4/accreditation/frontend/pages/DossierPage";
import { AdminUsersPage } from "./admin/AdminUsersPage";
import { ChangePasswordPage, LoginPage } from "./auth/AuthPages";
import { useAuth } from "./auth/AuthContext";
import { CourseOutcomesPage } from "./curriculum/CourseOutcomesPage";
import { ProgramCoursesPage, ProgramVersionsPage } from "./curriculum/CurriculumPages";
import { SubjectOfferingsPage } from "../../../modules/common/curriculum/frontend/pages/SubjectOfferingsPage";
import { OfferingsByPeriodPage } from "../../../modules/common/curriculum/frontend/pages/OfferingPages";
import { AssessmentOverviewPage, CourseAssessmentPage, CourseStudentsPage, StudentGradesPage } from "../../../modules/common/curriculum/frontend/pages/AcademicPages";
import { MyTranscriptPage, StudentDirectoryPage, TranscriptPage } from "../../../modules/common/curriculum/frontend/pages/DirectoryPages";
import { MyCourseDetailPage, MyCoursesPage } from "../../../modules/common/curriculum/frontend/pages/StudentCoursePages";
import { GradingPolicyPage, LecturersPage, OrgUnitsPage } from "../../../modules/common/curriculum/frontend/pages/OrganizationPages";
import { UniversitiesPage, UniversityProgramsPage } from "./curriculum/UniversityPages";
import {
  CloPloMatrixPage,
  CoursePloMatrixPage,
  DataValidationPage,
  PloListPage,
} from "./curriculum/OutcomeManagementPages";
import { webModules } from "./module-registry";
import { ReportingPage } from "../../../modules/sv5/reporting/frontend";
import { AppHeader, AppTabs } from "./shell/AppHeader";
import { Home } from "./shell/Home";

const roleLabels = {
  admin: "Admin tổng",
  school_admin: "Admin trường",
  lecturer: "Giảng viên",
  student: "Sinh viên",
} as const;

const roleDescriptions = {
  admin: "Tạo trường, tài khoản admin trường và quản lý toàn hệ thống.",
  school_admin: "Quản lý tài khoản, tài nguyên của trường và phê duyệt sửa điểm.",
  lecturer: "Tra cứu tài nguyên của trường, nhập điểm lớp được phân công và gửi yêu cầu sửa điểm sau công bố.",
  student: "Tra cứu CTĐT, chuẩn đầu ra và bảng điểm đã công bố.",
} as const;

function ModulePage({ module }: { module: FrontendModuleDefinition }) {
  return <section className="admin-page">
    <header className="workspace-heading">
      <div><h1>{module.label}</h1><p>{module.summary}</p></div>
    </header>
    <div className="notice-panel">
      <span className="module-code">{module.shortLabel}</span>
      <div><h2>Phân hệ chưa có màn hình nghiệp vụ</h2><p>Các chức năng bên dưới chưa được triển khai trong phiên bản đang chạy.</p></div>
    </div>
    <div className="capability-list" aria-label="Phạm vi phân hệ">
      {module.features.map((feature, index) => <div key={feature}><span>{String(index + 1).padStart(2, "0")}</span><strong>{feature}</strong><small>Chưa triển khai</small></div>)}
    </div>
  </section>;
}

/** Đường dẫn cũ ("lớp theo học kỳ", lớp sinh hoạt đã bỏ) chuyển về danh sách lớp học phần. */
function LegacyClassesRedirect() {
  const { versionId } = useParams();
  return <Navigate to={`/curriculum/versions/${versionId}/offerings`} replace />;
}

export function App() {
  const { loading, user, logout } = useAuth();
  const location = useLocation();

  if (loading) return <main className="auth-shell"><div className="session-loading"><GraduationCap size={30} weight="fill" aria-hidden="true" /><p>Đang khôi phục phiên đăng nhập…</p></div></main>;
  if (!user) return <LoginPage />;
  if (user.mustChangePassword) return <ChangePasswordPage />;

  const canChat = true;
  const isStaff = user.role !== "student";
  const isAdmin = (user.role === "admin" || user.role === "school_admin");
  const allowedModules = webModules.filter((module) =>
    module.id === "curriculum" ||
    module.id === "accreditation" ||
    (module.id === "reporting" && isAdmin));

  return <div className={`app-shell ${location.pathname === "/knowledge/chat" ? "app-shell--chat" : ""}`}>
    <AppHeader modules={allowedModules} canChat={canChat} isAdmin={isAdmin} fullName={user.fullName} email={user.email} roleLabel={roleLabels[user.role]} onLogout={() => void logout()} />
    <main className="workspace-content">
      {location.pathname !== "/knowledge/chat" && <SchoolScope user={user} />}
      <Routes>
        {user.role !== "student" && <Route path="/grade-correction-requests" element={<GradeCorrectionsPage isAdmin={isAdmin} />} />}
        <Route path="/" element={<Home canAccredit={user.role !== "student"} canChat={canChat} isAdmin={isAdmin} roleDescription={roleDescriptions[user.role]} />} />
        {canChat && <Route path="/knowledge/chat" element={<KnowledgeChatPage />} />}
        {canChat && <Route path="/knowledge/sources/:documentId/:ordinal" element={<KnowledgeSourcePage />} />}
        <Route path="/curriculum/universities/:universityId" element={<UniversityProgramsPage />} />
        <Route path="/curriculum/programs/:programId" element={<ProgramVersionsPage />} />
        <Route path="/curriculum/versions/:versionId" element={<ProgramCoursesPage />} />
        {isStaff && <Route path="/curriculum/universities/:universityId/org-units" element={<OrgUnitsPage isAdmin={isAdmin} />} />}
        {isStaff && <Route path="/curriculum/universities/:universityId/grading-policy" element={<GradingPolicyPage isAdmin={isAdmin} />} />}
        {isAdmin && <Route path="/curriculum/universities/:universityId/students" element={<StudentDirectoryPage />} />}
        <Route path="/curriculum/universities/:universityId/students/:studentId/transcript" element={<TranscriptPage />} />
        {isStaff && <Route path="/curriculum/versions/:versionId/assessment-scheme" element={<AssessmentOverviewPage />} />}
        {isStaff && <Route path="/curriculum/versions/:versionId/courses/:courseId/assessment" element={<CourseAssessmentPage isAdmin={isAdmin} />} />}
        {isStaff && <Route path="/curriculum/versions/:versionId/courses/:courseId/offerings" element={<SubjectOfferingsPage />} />}
        {isStaff && <Route path="/curriculum/versions/:versionId/offerings" element={<OfferingsByPeriodPage isAdmin={isAdmin} />} />}
        {isStaff && <Route path="/curriculum/versions/:versionId/classes/*" element={<LegacyClassesRedirect />} />}
        {isStaff && <Route path="/curriculum/versions/:versionId/home-classes/*" element={<LegacyClassesRedirect />} />}
        {isStaff && <Route path="/curriculum/versions/:versionId/offerings/:offeringId/students" element={<CourseStudentsPage isAdmin={isAdmin} userId={user.id} />} />}
        {isStaff && <Route path="/curriculum/versions/:versionId/offerings/:offeringId/students/:enrollmentId/grades" element={<StudentGradesPage isAdmin={isAdmin} />} />}
        {user.role === "student" && <Route path="/me/transcript" element={<MyTranscriptPage />} />}
        {user.role === "student" && <Route path="/me/offerings" element={<MyCoursesPage />} />}
        {user.role === "student" && <Route path="/me/offerings/:offeringId" element={<MyCourseDetailPage />} />}
        {isAdmin && <Route path="/admin/lecturers" element={<LecturersPage />} />}
        <Route path="/curriculum/versions/:versionId/courses/:courseId/outcomes" element={<CourseOutcomesPage />} />
        {isStaff && <Route path="/curriculum/versions/:versionId/offerings/:offeringId/grade-grid" element={<GradeGridPage />} />}
        <Route path="/curriculum/versions/:versionId/outcome-dashboard" element={<OutcomeDashboardPage />} />
        <Route path="/curriculum/versions/:versionId/plos" element={<PloListPage />} />
        <Route path="/curriculum/versions/:versionId/course-plo-matrix" element={<CoursePloMatrixPage />} />
        <Route path="/curriculum/versions/:versionId/clo-plo-matrix" element={<CloPloMatrixPage />} />
        <Route path="/curriculum/versions/:versionId/validation" element={<DataValidationPage />} />
        <Route path="/accreditation/frameworks/:frameworkId" element={<AccreditationFrameworkDetailPage />} />
        {isStaff && <Route path="/accreditation/rounds/:accreditationId/*" element={<DossierPage />} />}
        {isAdmin && <Route path="/admin/knowledge" element={<KnowledgeBasePage />} />}
        {isAdmin && <Route path="/admin/users" element={<AdminUsersPage />} />}
        {allowedModules.map((module) => <Route key={module.id} path={module.route} element={
          module.id === "curriculum"
            ? <UniversitiesPage />
            : module.id === "accreditation"
              ? <AccreditationFrameworksPage />
              : module.id === "reporting" ? <ReportingPage /> : <ModulePage module={module} />
        } />)}
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </main>
    <AppTabs modules={allowedModules} />
  </div>;
}
