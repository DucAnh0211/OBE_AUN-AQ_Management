import type { CurriculumProgram, PagedResult } from "../../../common/curriculum/frontend/types";

export type { PagedResult };

export type FrameworkStatus = "draft" | "published" | "retired";
export type TranslationStatus = "official" | "reviewed" | "draft" | "machine_translated";

export type FrameworkSummary = {
  id: number;
  code: string;
  version: string;
  assessmentLevel: string;
  defaultLanguage: string;
  status: FrameworkStatus;
  sourceTitle: string;
  sourceUrl: string | null;
  criterionCount: number;
  requirementCount: number;
  publishedAt: string | null;
  retiredAt: string | null;
};

export type RequirementTree = {
  id: number;
  code: string;
  displayOrder: number;
  sourcePage: number | null;
  statement: string;
  language: string;
  translationStatus: string;
};

export type CriterionTree = {
  id: number;
  code: string;
  displayOrder: number;
  title: string;
  language: string;
  translationStatus: string;
  requirements: RequirementTree[];
};

export type FrameworkTree = {
  id: number;
  code: string;
  version: string;
  status: FrameworkStatus;
  requestedLanguage: string;
  defaultLanguage: string;
  criterionCount: number;
  requirementCount: number;
  criteria: CriterionTree[];
};

export type TranslationText = {
  title?: string | null;
  statement?: string | null;
  description?: string | null;
  guidance?: string | null;
  status?: TranslationStatus | null;
  source?: string | null;
};

export type CreateFrameworkInput = {
  code: string;
  version: string;
  assessmentLevel: "programme";
  defaultLanguage: string;
  sourceTitle: string;
  sourceUrl: string | null;
};

export type UpdateFrameworkInput = {
  defaultLanguage: string;
  sourceTitle: string;
  sourceUrl: string | null;
};

export type CriterionInput = {
  code: string;
  displayOrder: number;
  translations?: Record<string, TranslationText>;
};

export type RequirementInput = {
  code: string;
  displayOrder: number;
  sourcePage: number | null;
  translations?: Record<string, TranslationText>;
};

export type ImportCriterion = CriterionInput & { requirements: RequirementInput[] };
export type FrameworkImportInput = CreateFrameworkInput & { criteria: ImportCriterion[] };

export type ImportValidationResult = {
  valid: boolean;
  code: string | null;
  version: string | null;
  criterionCount: number;
  requirementCount: number;
  errors: Record<string, string[]>;
};

export type AccreditationProblem = {
  title?: string;
  detail?: string;
  status?: number;
  code?: string;
  errors?: Record<string, string[]>;
};

export type AccreditationStatus = "in_progress" | "self_assessed" | "accredited" | "not_met";
export type EffectiveAccreditationStatus = AccreditationStatus | "expired";

export type ProgramAccreditation = {
  id: number;
  programId: number;
  frameworkId: number;
  frameworkCode: string;
  frameworkVersion: string;
  status: AccreditationStatus;
  effectiveStatus: EffectiveAccreditationStatus;
  assessedOn: string;
  validUntil: string | null;
  verdictRating: number | null;
  note: string | null;
  createdAt: string;
  updatedAt: string;
};

export type ProgramAccreditationInput = {
  frameworkId: number | null;
  status: AccreditationStatus;
  assessedOn: string | null;
  validUntil: string | null;
  verdictRating: number | null;
  note: string | null;
};

export type DirectoryUniversity = {
  id: number;
  code: string;
  name: string;
  programCount: number;
  accreditedProgramCount: number;
};

export type DirectoryProgram = {
  program: CurriculumProgram;
  accreditation: ProgramAccreditation | null;
};

// ---- Evidence dossier: three-layer graph (AUN requirement → SAR claim → evidence) ----

export type EvidenceKind = "lms_data" | "document" | "sar_excerpt";
export type EvidenceStatus = "temporary" | "active" | "superseded" | "disabled";
export type LmsSource = "plo_catalog" | "clo_plo_matrix" | "course_list" | "assessment_scheme" | "outcome_snapshot" | "gpa_summary";

export type EvidenceRequirementLink = { requirementId: number; requirementCode: string; source: string; confirmed: boolean; confirmedBy: number | null; reason: string | null };
export type EvidenceClaimLink = { claimId: number; relation: "cited" | "matched" | "excerpt"; source: string; confirmed: boolean; confirmedBy: number | null };

export type Evidence = {
  id: number;
  accreditationId: number;
  code: string | null;
  title: string;
  kind: EvidenceKind;
  status: EvidenceStatus;
  summary: string | null;
  documentId: string | null;
  fileName: string | null;
  lmsSource: LmsSource | null;
  sha256: string | null;
  capturedAt: string | null;
  originClaimId: number | null;
  excerptText: string | null;
  locator: string | null;
  supersededById: number | null;
  requirements: EvidenceRequirementLink[];
  claims: EvidenceClaimLink[];
  programCourseIds: number[];
  createdBy: number;
  createdAt: string;
  updatedAt: string;
  // Type chosen by a person; the AI Evidence Assistant's summary and type stay apart until a person takes them over.
  docType: DocType | null;
  aiStatus: "done" | "failed" | "skipped" | null;
  aiSummary: string | null;
  aiDocType: DocType | null;
  aiError: string | null;
  aiModel: string | null;
  aiAnalyzedAt: string | null;
  // Knowledge base index of the file (SV4 ingestion, cited by the SV5 chatbot); null when it has no index job.
  knowledgeStatus: KnowledgeStatus | null;
};

export type DocType = "decision_regulation" | "programme_spec" | "syllabus" | "meeting_minutes" | "survey_feedback" | "report"
  | "exam_rubric" | "plan" | "statistics" | "other";

// kind "real" = documents and LMS data, without temporary SAR excerpts.
export type EvidenceFilter = { q?: string; kind?: EvidenceKind | "real" | ""; status?: string; requirementId?: number; programCourseId?: number; code?: string; page?: number; docType?: DocType | "" };

export type EvidenceExpectation = { id: number; criterionId: number; criterionCode: string; title: string; kind: "document" | "lms_data"; lmsSource: LmsSource | null; sourcePage: number | null; displayOrder: number };

export type SarStatus = "uploaded" | "outlined" | "cutting" | "sectioned" | "extracting" | "failed";
export type OutlineKind = "requirement" | "criterion" | "merge" | "none";
export type OutlineSource = "bookmark" | "heading" | "detected";
export type SectionClaimsStatus = "queued" | "running" | "done" | "failed";

// One entry of the SAR's own outline, with the place the system suggests and the place a person confirmed.
export type SarOutlineNode = {
  id: number;
  ordinal: number;
  level: number;
  title: string;
  locator: string;
  suggestedKind: OutlineKind;
  suggestedCriterionId: number | null;
  suggestedRequirementId: number | null;
  suggestedCode: string | null;
  confidence: number;
  suggestionReason: string | null;
  kind: OutlineKind | null;
  criterionId: number | null;
  requirementId: number | null;
  code: string | null;
  reviewedBy: number | null;
  reviewedAt: string | null;
};

// Content of a section in reading order; an image is fetched separately.
export type SarBlock = {
  id: number;
  ordinal: number;
  kind: "text" | "table" | "image";
  text: string | null;
  rows: string[][] | null;
  contentType: string | null;
  label: string | null;
  locator: string;
};

export type SarDocument = {
  id: number;
  accreditationId: number;
  documentId: string;
  title: string;
  fileName: string;
  status: SarStatus;
  model: string | null;
  promptVersion: string | null;
  error: string | null;
  warning: string | null;
  attempts: number;
  outlineSource: OutlineSource | null;
  nodeCount: number;
  unreviewedNodeCount: number;
  sectionCount: number;
  claimCount: number;
  proposedClaimCount: number;
  knowledgeStatus: KnowledgeStatus | null;
  createdBy: number;
  createdAt: string;
  updatedAt: string;
};

export type SarSection = {
  id: number;
  criterionCode: string;
  requirementId: number | null;
  requirementCode: string | null;
  heading: string;
  preview: string;
  textLength: number;
  locatorStart: string;
  locatorEnd: string | null;
  ordinal: number;
  claimCount: number;
  // Images and tables cut out of the section: blocks of their own, not text.
  figureCount: number;
  tableCount: number;
  claimsStatus: SectionClaimsStatus | null;
  claimsError: string | null;
  blocks: SarBlock[] | null;
  text: string | null;
};

export type ClaimStatus = "proposed" | "accepted" | "rejected";
export type SarClaimEvidence = { evidenceId: number; kind: EvidenceKind; code: string | null; title: string; status: EvidenceStatus; relation: "cited" | "matched" | "excerpt"; source: string; confirmed: boolean };

export type SarClaim = {
  id: number;
  sectionId: number;
  ordinal: number;
  text: string;
  quote: string;
  requirementCodes: string[];
  citedCodes: string[];
  lmsTopics: LmsSource[];
  status: ClaimStatus;
  model: string | null;
  reviewedBy: number | null;
  evidence: SarClaimEvidence[];
};

export type GapStatus = "covered" | "sar_only" | "data_only" | "empty";

export type GapRequirement = {
  id: number;
  code: string;
  statement: string;
  status: GapStatus;
  claims: number;
  acceptedClaims: number;
  documents: number;
  lmsData: number;
  excerpts: number;
  pendingReview: number;
  rubric: RubricSummary | null;
};

export type GapExpectation = { id: number; title: string; kind: "document" | "lms_data"; lmsSource: LmsSource | null; sourcePage: number | null; status: "present" | "missing" | "manual" };
export type GapCriterion = { id: number; code: string; title: string; expectations: GapExpectation[]; requirements: GapRequirement[] };

export type GapSummary = {
  requirements: number;
  covered: number;
  sarOnly: number;
  dataOnly: number;
  empty: number;
  completionRate: number;
  claims: number;
  documents: number;
  lmsData: number;
  excerpts: number;
  pendingReview: number;
  rubricChecked: number;
  checkpointsTotal: number;
  checkpointsAddressed: number;
  checkpointsPartial: number;
  checkpointsUnclear: number;
};

export type GapReport = {
  accreditationId: number;
  programId: number;
  programCode: string;
  programName: string;
  frameworkId: number;
  frameworkCode: string;
  frameworkVersion: string;
  roundStatus: AccreditationStatus;
  assessedOn: string;
  sar: SarDocument | null;
  summary: GapSummary;
  criteria: GapCriterion[];
};

export type EvidenceSuggestion = { title: string; reason: string; kind: "document" | "lms_data"; expectation: string | null };
export type EvidenceMatch = { evidenceId: number; title: string; reason: string };
export type SuggestionResult = { model: string; promptVersion: string; suggestions: EvidenceSuggestion[]; matches: EvidenceMatch[] | null };

export type GenerateLmsInput = { source: LmsSource; versionId: number; snapshotId: string | null };

// --- AI SAR check against the rubric: checkpoints split from each requirement, judged by the AI with verbatim quotes.
export type CheckStatus = "running" | "done" | "failed" | "no_section";
export type FindingStatus = "addressed" | "partial" | "missing" | "unclear";
export type ReviewerFindingStatus = "addressed" | "partial" | "missing";

export type RubricSummary = { total: number; addressed: number; partial: number; missing: number; unclear: number; reviewed: number; checkStatus: CheckStatus | null };

export type RubricQuote = { text: string; blockId: number | null; locator: string | null };

export type CheckpointFinding = {
  id: number; checkpointId: number; code: string; ordinal: number; text: string;
  aiStatus: FindingStatus; aiRationale: string; quotes: RubricQuote[];
  reviewerStatus: ReviewerFindingStatus | null; reviewerNote: string | null; reviewedBy: number | null; reviewedAt: string | null;
  effectiveStatus: FindingStatus;
};

export type RequirementCheck = {
  id: number; requirementId: number; requirementCode: string; sectionId: number | null; status: CheckStatus;
  model: string | null; promptVersion: string | null; rubricVersion: string | null; droppedQuotes: number; error: string | null; updatedAt: string;
  counts: RubricSummary; findings: CheckpointFinding[];
};

export type AnalyzeAllResult = { queuedSections: number; noSectionRequirements: number; sar: SarDocument };

export type AiUsageSummary = { operation: "claims" | "rubric" | "evidence" | "suggestions" | "report"; model: string; records: number; inputTokens: number; outputTokens: number; calls: number; durationMs: number };

export type KnowledgeStatus = "uploaded" | "queued" | "processing" | "ready" | "failed" | "disabled";

// --- Frozen academic data of an LMS evidence (backend LmsPayloads, schema "lms-evidence/1"): aggregates only.
export type LmsProgramInfo = { id: number; code: string; name: string; versionId: number; versionCode: string; versionStatus: string };
export type LmsPloRow = { code: string; statement: string; levelCode: string | null };
export type LmsCourseRow = { id: number; code: string | null; name: string; credits: number; semester: string | null; displayOrder: number; countsTowardGpa: boolean };
export type LmsCoursePloRow = { courseCode: string | null; courseName: string; ploCode: string; weightCode: string; progressionCode: string };
export type LmsCloPloRow = { courseCode: string | null; cloCode: string; ploCode: string };
export type LmsComponentRow = { code: string; name: string; kind: string; weight: number; maxScore: number; clos: { cloCode: string; percent: number }[] };
export type LmsCourseScheme = { courseCode: string | null; courseName: string; revision: number; locked: boolean; totalWeight: number; components: LmsComponentRow[]; unassessedClos: string[] };
export type LmsAggregateRow = { courseCode: string | null; code: string; eligible: number; evaluated: number; achieved: number; missing: number; excluded: number;
  achievementRate: number | null; dataCoverageRate: number | null; meanScore: number | null; status: string };
export type LmsGpaPeriodRow = { period: string; students: number; withSemesterGpa: number; meanSemesterGpa: number | null; minSemesterGpa: number | null;
  maxSemesterGpa: number | null; withCumulativeGpa: number; meanCumulativeGpa: number | null };
type LmsBase = { schema: string; program: LmsProgramInfo };
export type LmsSnapshotInfo = { id: string; createdAt: string; schemaVersion?: string; sourceHash: string; status?: string };
export type LmsPayload =
  | LmsBase & { source: "plo_catalog"; plos: LmsPloRow[] }
  | LmsBase & { source: "course_list"; totalCredits: number; courses: LmsCourseRow[] }
  | LmsBase & { source: "clo_plo_matrix"; plos: string[]; coursePlo: LmsCoursePloRow[]; cloPlo: LmsCloPloRow[]; closWithoutPlo: string[] }
  | LmsBase & { source: "assessment_scheme"; courses: LmsCourseScheme[] }
  | LmsBase & { source: "outcome_snapshot"; snapshot: LmsSnapshotInfo; clos: LmsAggregateRow[]; plos: LmsAggregateRow[]; issues: { code: string; message: string }[] }
  | LmsBase & { source: "gpa_summary"; snapshot: LmsSnapshotInfo; scopeNote: string[]; periods: LmsGpaPeriodRow[] };

// --- AI self-assessment report (UC: báo cáo tự đánh giá AUN-QA do AI soạn, người duyệt).
// A reference is "E<evidence id>" (a file or LMS data of the dossier) or "D<n>" (a figure the system computed).
export type ReportStatement = { text: string; refs: string[] };
export type ReportContent = { situation: ReportStatement[]; strengths: ReportStatement[]; weaknesses: ReportStatement[]; improvements: ReportStatement[]; missingEvidence: string[] };
export type ReportSource = { ref: string; title: string; kind: string; evidenceId: number | null; detail: string | null };
export type ReportFact = { ref: string; group: string; text: string };
export type SelfAssessmentStatus = "draft" | "approved";
export type ReportSectionStatus = "pending" | "generated" | "failed" | "edited" | "approved";
export type SelfAssessmentSummary = {
  id: number; title: string; status: SelfAssessmentStatus; versionId: number; createdAt: string; createdBy: number; approvedAt: string | null;
  sections: number; drafted: number; approved: number; evidenceId: number | null;
};
export type SelfAssessmentSection = {
  id: number; criterionId: number; criterionCode: string; criterionTitle: string; displayOrder: number; status: ReportSectionStatus;
  content: ReportContent | null; sources: ReportSource[]; unsupportedStatements: number; suggestedRating: number | null; rating: number | null;
  ratingRationale: string | null; model: string | null; promptVersion: string | null; droppedRefs: number; error: string | null;
  generatedAt: string | null; updatedAt: string; approvedAt: string | null; revision: number;
};
export type SelfAssessmentReport = {
  id: number; accreditationId: number; title: string; status: SelfAssessmentStatus; versionId: number; programCode: string; programName: string;
  frameworkCode: string; frameworkVersion: string; createdAt: string; createdBy: number; updatedAt: string; approvedAt: string | null;
  approvedBy: number | null; evidenceId: number | null; averageRating: number | null; facts: ReportFact[]; sections: SelfAssessmentSection[];
};
// Each part is one statement per line, references written as [E12] or [D3].
export type UpdateReportSectionInput = {
  revision: number; situation: string; strengths: string; weaknesses: string; improvements: string; missingEvidence: string;
  rating: number | null; ratingRationale: string | null;
};
