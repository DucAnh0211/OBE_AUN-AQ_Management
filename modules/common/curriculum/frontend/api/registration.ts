import { apiJson } from "../../../../../shared/frontend/auth-client";
import type { MyCourseOffering, MyCourseOfferingDetail, RegistrationOffering } from "../types/registration";
const root = "/api/curriculum/me";
/** Sinh viên tự đăng ký lớp học phần và theo dõi điểm của mình. */
export const registrationApi = {
  open: (search: string) => apiJson<RegistrationOffering[]>(`${root}/registration?${new URLSearchParams({ search })}`),
  mine: () => apiJson<MyCourseOffering[]>(`${root}/offerings`),
  detail: (offeringId: number) => apiJson<MyCourseOfferingDetail>(`${root}/offerings/${offeringId}`),
  register: (offeringId: number) => apiJson<MyCourseOffering[]>(`${root}/offerings/${offeringId}`, { method: "POST" }),
  cancel: (offeringId: number) => apiJson<MyCourseOffering[]>(`${root}/offerings/${offeringId}`, { method: "DELETE" }),
};
