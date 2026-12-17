import { apiBaseUrl } from "../../../../shared/frontend/api-config";
import { authenticatedFetch } from "../../../../shared/frontend/auth-client";
import type {
  AccreditationProblem,
  AiUsageSummary,
  AnalyzeAllResult,
  ClaimStatus,
  DocType,
  RequirementCheck,
  ReviewerFindingStatus,
  CreateFrameworkInput,
  Evidence,
  EvidenceExpectation,
  EvidenceFilter,
  GapReport,
  GenerateLmsInput,
  OutlineKind,
  SarClaim,
  SarDocument,
  SarOutlineNode,
  SarSection,
  SelfAssessmentReport,
  SelfAssessmentSummary,
  UpdateReportSectionInput,
  SuggestionResult,
  CriterionInput,
  DirectoryProgram,
  DirectoryUniversity,
  PagedResult,
  ProgramAccreditation,
  ProgramAccreditationInput,
  FrameworkImportInput,
  FrameworkSummary,
  FrameworkTree,
  ImportValidationResult,
  RequirementInput,
  TranslationText,
  UpdateFrameworkInput,
} from "./types";

export class AccreditationApiError extends Error {
  constructor(
    message: string,
    public readonly status: number,
    public readonly fieldErrors: Record<string, string[]> = {},
    public readonly code?: string,
  ) {
    super(message);
    this.name = "AccreditationApiError";
  }
}

async function send(path: string, init?: RequestInit): Promise<Response> {
  let response: Response;
  try {
    response = await authenticatedFetch(`${apiBaseUrl}${path}`, {
      ...init,
      headers: {
        // Multipart bodies set their own boundary header.
        ...(init?.body && !(init.body instanceof FormData) ? { "Content-Type": "application/json" } : {}),
        ...init?.headers,
      },
    });
  } catch {
    throw new AccreditationApiError("Không thể kết nối đến backend. Hãy kiểm tra API đang chạy.", 0);
  }
  if (!response.ok) {
    let problem: AccreditationProblem = {};
    try { problem = await response.json() as AccreditationProblem; } catch { /* Response không có JSON hợp lệ. */ }
    throw new AccreditationApiError(
      problem.detail ?? problem.title ?? `Yêu cầu thất bại (HTTP ${response.status}).`,
      response.status,
      problem.errors,
      problem.code,
    );
  }
  return response;
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await send(path, init);
  if (response.status === 204) return undefined as T;
  return await response.json() as T;
}

function form(values: Record<string, string | Blob | null | undefined>) {
  const data = new FormData();
  Object.entries(values).forEach(([key, value]) => { if (value !== null && value !== undefined && value !== "") data.set(key, value); });
  return data;
}

function query(values: Record<string, string | undefined>) {
  const params = new URLSearchParams();
  Object.entries(values).forEach(([key, value]) => { if (value) params.set(key, value); });
  return params.toString();
}

const base = "/api/accreditation";

export const accreditationApi = {
  directoryUniversities: (page: number, pageSize: number, search: string) =>
    request<PagedResult<DirectoryUniversity>>(`${base}/directory/universities?${query({ page: String(page), pageSize: String(pageSize), q: search })}`),
  directoryPrograms: (universityId: number, status: "accredited" | "all", page: number, pageSize: number, search: string) =>
    request<PagedResult<DirectoryProgram>>(`${base}/directory/universities/${universityId}/programs?${query({ status, page: String(page), pageSize: String(pageSize), q: search })}`),
  programAccreditations: (programId: number) =>
    request<ProgramAccreditation[]>(`${base}/directory/programs/${programId}/accreditations`),
  createProgramAccreditation: (programId: number, input: ProgramAccreditationInput) =>
    request<ProgramAccreditation>(`${base}/programs/${programId}/accreditations`, { method: "POST", body: JSON.stringify(input) }),
  updateProgramAccreditation: (id: number, input: ProgramAccreditationInput) =>
    request<ProgramAccreditation>(`${base}/program-accreditations/${id}`, { method: "PUT", body: JSON.stringify(input) }),
  deleteProgramAccreditation: (id: number) =>
    request<void>(`${base}/program-accreditations/${id}`, { method: "DELETE" }),
  listFrameworks: (status = "", search = "") =>
    request<FrameworkSummary[]>(`${base}/frameworks?${query({ status, q: search })}`),
  getFramework: (id: number) => request<FrameworkSummary>(`${base}/frameworks/${id}`),
  getTree: (id: number, language: string) =>
    request<FrameworkTree>(`${base}/frameworks/${id}/tree?${query({ language })}`),
  createFramework: (input: CreateFrameworkInput) =>
    request<FrameworkSummary>(`${base}/frameworks`, { method: "POST", body: JSON.stringify(input) }),
  updateFramework: (id: number, input: UpdateFrameworkInput) =>
    request<FrameworkSummary>(`${base}/frameworks/${id}`, { method: "PUT", body: JSON.stringify(input) }),
  deleteFramework: (id: number) =>
    request<void>(`${base}/frameworks/${id}`, { method: "DELETE" }),
  addCriterion: (frameworkId: number, input: CriterionInput) =>
    request<{ id: number }>(`${base}/frameworks/${frameworkId}/criteria`, { method: "POST", body: JSON.stringify(input) }),
  updateCriterion: (frameworkId: number, criterionId: number, input: CriterionInput) =>
    request<void>(`${base}/frameworks/${frameworkId}/criteria/${criterionId}`, { method: "PUT", body: JSON.stringify(input) }),
  deleteCriterion: (frameworkId: number, criterionId: number) =>
    request<void>(`${base}/frameworks/${frameworkId}/criteria/${criterionId}`, { method: "DELETE" }),
  upsertCriterionTranslation: (frameworkId: number, criterionId: number, language: string, input: TranslationText) =>
    request<void>(`${base}/frameworks/${frameworkId}/criteria/${criterionId}/translations/${language}`, { method: "PUT", body: JSON.stringify(input) }),
  addRequirement: (frameworkId: number, criterionId: number, input: RequirementInput) =>
    request<{ id: number }>(`${base}/frameworks/${frameworkId}/criteria/${criterionId}/requirements`, { method: "POST", body: JSON.stringify(input) }),
  updateRequirement: (frameworkId: number, requirementId: number, input: RequirementInput) =>
    request<void>(`${base}/frameworks/${frameworkId}/requirements/${requirementId}`, { method: "PUT", body: JSON.stringify(input) }),
  deleteRequirement: (frameworkId: number, requirementId: number) =>
    request<void>(`${base}/frameworks/${frameworkId}/requirements/${requirementId}`, { method: "DELETE" }),
  upsertRequirementTranslation: (frameworkId: number, requirementId: number, language: string, input: TranslationText) =>
    request<void>(`${base}/frameworks/${frameworkId}/requirements/${requirementId}/translations/${language}`, { method: "PUT", body: JSON.stringify(input) }),
  previewImport: (input: FrameworkImportInput) =>
    request<ImportValidationResult>(`${base}/framework-imports/preview`, { method: "POST", body: JSON.stringify(input) }),
  importFramework: (input: FrameworkImportInput) =>
    request<FrameworkSummary>(`${base}/framework-imports`, { method: "POST", body: JSON.stringify(input) }),
  publishFramework: (id: number) =>
    request<FrameworkSummary>(`${base}/frameworks/${id}/publish`, { method: "POST" }),
  retireFramework: (id: number) =>
    request<FrameworkSummary>(`${base}/frameworks/${id}/retire`, { method: "POST" }),
  evidenceExpectations: (frameworkId: number) =>
    request<EvidenceExpectation[]>(`${base}/frameworks/${frameworkId}/evidence-expectations`),
};

const round = (id: number) => `${base}/accreditations/${id}`;

// Evidence dossier of one accreditation round: gap analysis, SAR claims and the evidence store.
export const dossierApi = {
  // A dossier lives on an accreditation round: starting one opens a round "in progress" from today under the
  // latest published AUN-QA programme framework. It becomes a result only when the school records one.
  startSelfAssessment: async (programId: number) => {
    const frameworks = (await accreditationApi.listFrameworks("published"))
      .filter((f) => f.assessmentLevel === "programme")
      .sort((a, b) => (b.publishedAt ?? "").localeCompare(a.publishedAt ?? ""));
    if (!frameworks.length) throw new AccreditationApiError("Chưa có bộ tiêu chí AUN-QA nào được công bố.", 409);
    return accreditationApi.createProgramAccreditation(programId, {
      frameworkId: frameworks[0].id, status: "in_progress", assessedOn: new Date().toLocaleDateString("sv-SE"),
      validUntil: null, verdictRating: null, note: "Hồ sơ tự đánh giá AUN-QA",
    });
  },
  gap: (id: number) => request<GapReport>(`${round(id)}/gap`),
  suggestions: (id: number, requirementId: number) =>
    request<SuggestionResult>(`${round(id)}/requirements/${requirementId}/suggestions`, { method: "POST" }),

  sars: (id: number) => request<SarDocument[]>(`${round(id)}/sars`),
  sar: (id: number, sarId: number) => request<SarDocument>(`${round(id)}/sars/${sarId}`),
  uploadSar: (id: number, file: File, title: string) =>
    request<SarDocument>(`${round(id)}/sars`, { method: "POST", body: form({ file, title }) }),
  processSar: (id: number, sarId: number) => request<SarDocument>(`${round(id)}/sars/${sarId}/process`, { method: "POST" }),
  sarSections: (id: number, sarId: number) => request<SarSection[]>(`${round(id)}/sars/${sarId}/sections`),
  sarSection: (id: number, sarId: number, sectionId: number) => request<SarSection>(`${round(id)}/sars/${sarId}/sections/${sectionId}`),
  sarOriginal: async (id: number, sarId: number) => (await send(`${round(id)}/sars/${sarId}/original`)).blob(),
  sarBlockImage: async (id: number, sarId: number, blockId: number) => (await send(`${round(id)}/sars/${sarId}/blocks/${blockId}/image`)).blob(),
  analyzeSection: (id: number, sarId: number, sectionId: number) =>
    request<SarSection>(`${round(id)}/sars/${sarId}/sections/${sectionId}/analyze`, { method: "POST" }),
  outline: (id: number, sarId: number) => request<SarOutlineNode[]>(`${round(id)}/sars/${sarId}/outline`),
  mapNode: (id: number, sarId: number, nodeId: number, place: { kind: OutlineKind; criterionId?: number | null; requirementId?: number | null }) =>
    request<SarOutlineNode>(`${round(id)}/sars/${sarId}/outline/${nodeId}`, { method: "PUT", body: JSON.stringify(place) }),
  acceptSuggestions: (id: number, sarId: number, minConfidence?: number) =>
    request<SarOutlineNode[]>(`${round(id)}/sars/${sarId}/outline/accept`, { method: "POST", body: JSON.stringify({ minConfidence: minConfidence ?? null }) }),
  confirmOutline: (id: number, sarId: number) => request<SarDocument>(`${round(id)}/sars/${sarId}/outline/confirm`, { method: "POST" }),
  reopenOutline: (id: number, sarId: number) => request<SarDocument>(`${round(id)}/sars/${sarId}/outline/reopen`, { method: "POST" }),
  sarClaims: (id: number, sarId: number, requirementId?: number, status?: string) =>
    request<SarClaim[]>(`${round(id)}/sars/${sarId}/claims?${query({ requirementId: requirementId ? String(requirementId) : undefined, status })}`),
  reviewClaim: (id: number, sarId: number, claimId: number, status: ClaimStatus) =>
    request<SarClaim>(`${round(id)}/sars/${sarId}/claims/${claimId}/review`, { method: "POST", body: JSON.stringify({ status }) }),
  // AI SAR check against the rubric (runs with the claims of each analysed section).
  analyzeAll: (id: number, sarId: number) => request<AnalyzeAllResult>(`${round(id)}/sars/${sarId}/analyze-all`, { method: "POST" }),
  checks: (id: number, sarId: number, requirementId?: number) =>
    request<RequirementCheck[]>(`${round(id)}/sars/${sarId}/checks?${query({ requirementId: requirementId ? String(requirementId) : undefined })}`),
  reviewFinding: (id: number, sarId: number, findingId: number, status: ReviewerFindingStatus | null, note: string | null) =>
    request<RequirementCheck>(`${round(id)}/sars/${sarId}/findings/${findingId}/review`, { method: "PUT", body: JSON.stringify({ status, note }) }),
  checksCsv: async (id: number, sarId: number) => (await send(`${round(id)}/sars/${sarId}/checks/export?format=csv`)).blob(),
  aiUsage: (id: number) => request<AiUsageSummary[]>(`${round(id)}/ai-usage`),

  evidences: (id: number, filter: EvidenceFilter) => request<PagedResult<Evidence>>(`${round(id)}/evidences?${query({
    q: filter.q, kind: filter.kind || undefined, status: filter.status, code: filter.code, page: filter.page ? String(filter.page) : undefined,
    docType: filter.docType || undefined,
    requirementId: filter.requirementId ? String(filter.requirementId) : undefined,
    programCourseId: filter.programCourseId ? String(filter.programCourseId) : undefined })}`),
  evidence: (id: number, evidenceId: number) => request<Evidence>(`${round(id)}/evidences/${evidenceId}`),
  uploadEvidence: (id: number, input: { file: File; title: string; code: string; summary: string; requirementIds: number[] }) =>
    request<Evidence>(`${round(id)}/evidences/documents`, { method: "POST", body: form({
      file: input.file, title: input.title, code: input.code, summary: input.summary, requirementIds: input.requirementIds.join(",") }) }),
  // docType: undefined keeps the type, "" clears it.
  updateEvidence: (id: number, evidenceId: number, input: { title: string; code: string | null; summary: string | null; docType?: DocType | "" }) =>
    request<Evidence>(`${round(id)}/evidences/${evidenceId}`, { method: "PUT", body: JSON.stringify(input) }),
  analyzeEvidence: (id: number, evidenceId: number) => request<Evidence>(`${round(id)}/evidences/${evidenceId}/analyze`, { method: "POST" }),
  disableEvidence: (id: number, evidenceId: number) => request<void>(`${round(id)}/evidences/${evidenceId}/disable`, { method: "POST" }),
  generateLms: (id: number, input: GenerateLmsInput) =>
    request<Evidence>(`${round(id)}/evidences/lms`, { method: "POST", body: JSON.stringify(input) }),
  payload: (id: number, evidenceId: number) => request<unknown>(`${round(id)}/evidences/${evidenceId}/payload`),
  original: async (id: number, evidenceId: number) => (await send(`${round(id)}/evidences/${evidenceId}/original`)).blob(),
  linkRequirement: (id: number, evidenceId: number, requirementId: number) =>
    request<Evidence>(`${round(id)}/evidences/${evidenceId}/requirements/${requirementId}`, { method: "PUT" }),
  confirmRequirement: (id: number, evidenceId: number, requirementId: number) =>
    request<Evidence>(`${round(id)}/evidences/${evidenceId}/requirements/${requirementId}/confirm`, { method: "POST" }),
  unlinkRequirement: (id: number, evidenceId: number, requirementId: number) =>
    request<Evidence>(`${round(id)}/evidences/${evidenceId}/requirements/${requirementId}`, { method: "DELETE" }),
  confirmClaim: (id: number, evidenceId: number, claimId: number) =>
    request<Evidence>(`${round(id)}/evidences/${evidenceId}/claims/${claimId}/confirm`, { method: "POST" }),
  unlinkClaim: (id: number, evidenceId: number, claimId: number) =>
    request<Evidence>(`${round(id)}/evidences/${evidenceId}/claims/${claimId}`, { method: "DELETE" }),

  // AI self-assessment report: one draft per AUN-QA criterion, edited and approved by a person.
  reports: (id: number) => request<SelfAssessmentSummary[]>(`${round(id)}/self-assessments`),
  createReport: (id: number, input: { versionId: number | null; title: string | null }) =>
    request<SelfAssessmentReport>(`${round(id)}/self-assessments`, { method: "POST", body: JSON.stringify(input) }),
  report: (id: number, reportId: number) => request<SelfAssessmentReport>(`${round(id)}/self-assessments/${reportId}`),
  deleteReport: (id: number, reportId: number) => request<void>(`${round(id)}/self-assessments/${reportId}`, { method: "DELETE" }),
  generateSection: (id: number, reportId: number, sectionId: number) =>
    request<SelfAssessmentReport>(`${round(id)}/self-assessments/${reportId}/sections/${sectionId}/generate`, { method: "POST" }),
  updateSection: (id: number, reportId: number, sectionId: number, input: UpdateReportSectionInput) =>
    request<SelfAssessmentReport>(`${round(id)}/self-assessments/${reportId}/sections/${sectionId}`, { method: "PUT", body: JSON.stringify(input) }),
  approveSection: (id: number, reportId: number, sectionId: number, revision: number) =>
    request<SelfAssessmentReport>(`${round(id)}/self-assessments/${reportId}/sections/${sectionId}/approve`, { method: "POST", body: JSON.stringify({ revision }) }),
  reopenSection: (id: number, reportId: number, sectionId: number, revision: number) =>
    request<SelfAssessmentReport>(`${round(id)}/self-assessments/${reportId}/sections/${sectionId}/reopen`, { method: "POST", body: JSON.stringify({ revision }) }),
  approveReport: (id: number, reportId: number) => request<SelfAssessmentReport>(`${round(id)}/self-assessments/${reportId}/approve`, { method: "POST" }),
  reopenReport: (id: number, reportId: number) => request<SelfAssessmentReport>(`${round(id)}/self-assessments/${reportId}/reopen`, { method: "POST" }),
  saveReportAsEvidence: (id: number, reportId: number) =>
    request<SelfAssessmentReport>(`${round(id)}/self-assessments/${reportId}/save-evidence`, { method: "POST" }),
  exportReport: async (id: number, reportId: number, format: "docx" | "pdf") =>
    (await send(`${round(id)}/self-assessments/${reportId}/export?format=${format}`)).blob(),
};
