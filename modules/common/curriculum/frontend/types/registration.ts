import type { AssessmentScheme, AttemptKind } from "./academics";
import type { CourseOffering } from "./offerings";

/** Lớp học phần đang mở đăng ký thuộc CTĐT sinh viên được gán. */
export type RegistrationOffering = { offering: CourseOffering; programName: string; registered: boolean; full: boolean };
/** Lớp học phần sinh viên đã đăng ký; kết quả chỉ có khi điểm đã công bố. */
export type MyCourseOffering = { offering: CourseOffering; enrollmentId: number; attemptKind: AttemptKind; canCancel: boolean; published: boolean;
  finalScore: number | null; letterGrade: string | null; gradePoint: number | null; passed: boolean | null; specialMark: string | null };
export type StudentClo = { code: string; statement: string; plos: string[] };
export type MyCourseOfferingDetail = { summary: MyCourseOffering; scheme: AssessmentScheme; clos: StudentClo[]; scores: Record<string, number | null> | null };
