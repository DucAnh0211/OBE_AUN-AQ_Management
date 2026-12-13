import { createContext, useContext } from "react";
import { Link } from "react-router-dom";
import type { CheckStatus, ClaimStatus, DocType, EvidenceKind, EvidenceRequirementLink, EvidenceStatus, FindingStatus, GapReport, GapStatus, KnowledgeStatus, LmsSource, SarStatus } from "../types";

export const docTypeLabels: Record<DocType, string> = {
  decision_regulation: "Quyết định, quy định",
  programme_spec: "Bản mô tả CTĐT",
  syllabus: "Đề cương học phần",
  meeting_minutes: "Biên bản họp",
  survey_feedback: "Khảo sát, phản hồi",
  report: "Báo cáo",
  exam_rubric: "Đề thi, rubric",
  plan: "Kế hoạch",
  statistics: "Số liệu, danh sách",
  other: "Khác",
};

// SAR check against the rubric: the verdict on one checkpoint, and the state of a requirement's check.
export const findingLabels: Record<FindingStatus, string> = { addressed: "Đáp ứng", partial: "Một phần", missing: "Thiếu", unclear: "Cần người kiểm tra" };
export const findingHints: Record<FindingStatus, string> = {
  addressed: "SAR mô tả cụ thể ý này, có câu trích nguyên văn làm căn cứ.",
  partial: "SAR có nhắc tới nhưng chung chung hoặc chỉ đáp ứng một phần.",
  missing: "SAR không nói tới ý này.",
  unclear: "AI cho là có nhưng không dẫn được câu nguyên văn trong SAR, hoặc không trả kết quả: người duyệt quyết định.",
};
export const checkLabels: Record<CheckStatus, string> = { running: "AI đang chấm", done: "Đã chấm", failed: "Chấm lỗi", no_section: "SAR không có mục" };

// Knowledge base index of a file: what the SV5 chatbot can cite.
export const knowledgeLabels: Record<KnowledgeStatus, string> = {
  uploaded: "KB: chưa index", queued: "KB: chờ index", processing: "KB: đang index", ready: "KB: chatbot dẫn được", failed: "KB: index lỗi",
  disabled: "KB: đã thu hồi",
};

export function KnowledgeChip({ status }: { status: KnowledgeStatus | null }) {
  if (!status) return null;
  return <span className={`status status--kb-${status}`} title="Trạng thái trong knowledge base: tài liệu ở trạng thái sẵn sàng thì chatbot dùng làm dẫn chứng">
    {knowledgeLabels[status]}</span>;
}

export const gapLabels: Record<GapStatus, string> = {
  covered: "Đủ minh chứng",
  sar_only: "SAR có, thiếu minh chứng",
  data_only: "Dữ liệu có, SAR chưa nói",
  empty: "Trống",
};

export const gapHints: Record<GapStatus, string> = {
  covered: "SAR có claim và có tài liệu hoặc dữ liệu học vụ đã được xác nhận.",
  sar_only: "SAR có claim nhưng chưa có minh chứng thật được xác nhận (chỉ có trích dẫn tạm hoặc liên kết chưa duyệt).",
  data_only: "SAR không nói tới tiêu chí này nhưng hệ thống có minh chứng: nên bổ sung vào SAR.",
  empty: "Cả SAR lẫn dữ liệu đều chưa có gì cho tiêu chí này.",
};

export const kindLabels: Record<EvidenceKind, string> = { document: "Tài liệu", lms_data: "Dữ liệu học vụ", sar_excerpt: "Trích dẫn SAR (tạm)" };
export const evidenceStatusLabels: Record<EvidenceStatus, string> = { active: "Hiệu lực", temporary: "Tạm thời", superseded: "Đã thay thế", disabled: "Vô hiệu hóa" };
export const claimLabels: Record<ClaimStatus, string> = { proposed: "Chờ duyệt", accepted: "Đã chấp nhận", rejected: "Đã bác bỏ" };
export const sarLabels: Record<SarStatus, string> = {
  uploaded: "Đang đọc mục lục", outlined: "Chờ ghép mục lục", cutting: "Đang cắt nội dung", sectioned: "Đã cắt theo tiêu chí",
  extracting: "AI đang phân tích", failed: "Lỗi",
};
export const relationLabels = { cited: "SAR dẫn", matched: "Khớp dữ liệu", excerpt: "Trích dẫn của claim" } as const;
export const lmsLabels: Record<LmsSource, string> = {
  plo_catalog: "Danh mục PLO",
  clo_plo_matrix: "Ma trận học phần–PLO, CLO–PLO",
  course_list: "Danh sách học phần",
  assessment_scheme: "Cơ cấu đánh giá học phần",
  outcome_snapshot: "Kết quả CLO/PLO (snapshot)",
  gpa_summary: "Thống kê GPA (snapshot)",
};
export const snapshotSources: LmsSource[] = ["outcome_snapshot", "gpa_summary"];

export function Chip({ kind, value, label, title }: { kind: string; value: string; label: string; title?: string }) {
  return <span className={`status status--${kind}-${value}`} title={title}>{label}</span>;
}

export function GapChip({ status }: { status: GapStatus }) {
  return <Chip kind="gap" value={status} label={gapLabels[status]} title={gapHints[status]} />;
}

export function KindChip({ kind }: { kind: EvidenceKind }) {
  return <span className="status status--kind">{kindLabels[kind]}</span>;
}

// Shared state of one dossier page: the gap report (header, requirements) and who may write.
export type DossierContextValue = { id: number; report: GapReport; canWrite: boolean; reload: () => Promise<void> };
export const DossierContext = createContext<DossierContextValue | null>(null);

export function useDossier() {
  const value = useContext(DossierContext);
  if (!value) throw new Error("useDossier must be used inside DossierPage");
  return value;
}

export function requirementsOf(report: GapReport) {
  return report.criteria.flatMap((c) => c.requirements.map((r) => ({ ...r, criterionCode: c.code })));
}

export const roundPath = (id: number) => `/accreditation/rounds/${id}`;

// The SAR reader at one section (or the first section of a requirement), optionally at one block of it.
export function readerPath(id: number, at: { sar?: number | null; section?: number | null; req?: number | null; block?: number | null } = {}) {
  const params = new URLSearchParams();
  if (at.sar) params.set("sar", String(at.sar));
  if (at.section) params.set("section", String(at.section));
  if (at.req) params.set("req", String(at.req));
  if (at.block) params.set("block", String(at.block));
  const query = params.toString();
  return `${roundPath(id)}/read${query ? `?${query}` : ""}`;
}

// The requirements a piece of evidence supports, each a link to its page. A link no reviewer has confirmed yet is
// drawn dashed and says so, instead of the old "4.2?".
export function RequirementChips({ links, empty = "—" }: { links: EvidenceRequirementLink[]; empty?: string }) {
  const { id } = useDossier();
  if (links.length === 0) return <span className="muted-text">{empty}</span>;
  const sorted = [...links].sort((a, b) => a.requirementCode.localeCompare(b.requirementCode, "vi", { numeric: true }));
  return <span className="dossier-reqchips">{sorted.map((l) =>
    <Link key={l.requirementId} to={`${roundPath(id)}/requirements/${l.requirementId}`}
      className={`dossier-reqchip${l.confirmed ? "" : " dossier-reqchip--pending"}`}
      title={l.confirmed ? `Tiêu chí ${l.requirementCode}` : `Tiêu chí ${l.requirementCode} – liên kết chưa được xác nhận`}>
      {l.requirementCode}{!l.confirmed && <span className="sr-only"> (chưa xác nhận)</span>}</Link>)}</span>;
}

// Words of the dossier that are not everyday Vietnamese, explained once, at the top of every tab.
export function Glossary() {
  return <details className="dossier-glossary">
    <summary>Thuật ngữ trong hồ sơ</summary>
    <dl>
      <div><dt>SAR</dt><dd>Báo cáo tự đánh giá (Self-Assessment Report) của chương trình đào tạo, được cắt theo từng tiêu chí AUN-QA để đọc.</dd></div>
      <div><dt>Nhận định (claim)</dt><dd>Một khẳng định SAR đưa ra cho tiêu chí, kèm câu trích nguyên văn. AI tách ra, người duyệt chấp nhận hoặc bác bỏ.</dd></div>
      <div><dt>Ý kiểm tra (rubric)</dt><dd>Các ý mà Guide AUN-QA v4.0 chờ SAR trả lời cho mỗi tiêu chí. “3/5 ý đáp ứng” nghĩa là SAR nói rõ 3 trong 5 ý.</dd></div>
      <div><dt>Minh chứng</dt><dd>Tài liệu tải lên (quyết định, biên bản, ảnh…) hoặc dữ liệu học vụ được hệ thống đóng băng làm bằng chứng.</dd></div>
      <div><dt>Mã SAR dẫn, chưa có file</dt><dd>Mã minh chứng SAR có nhắc tới nhưng kho chưa có tài liệu tương ứng (trước đây gọi là “trích dẫn tạm”).</dd></div>
      <div><dt>Chưa xác nhận</dt><dd>Liên kết giữa minh chứng và tiêu chí do hệ thống hoặc AI đề xuất, chưa được người duyệt kiểm tra. Chip viền đứt.</dd></div>
    </dl>
  </details>;
}

export async function saveBlob(blob: Blob, fileName: string) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
