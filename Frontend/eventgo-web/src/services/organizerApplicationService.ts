import { api } from "./api";
import type {
  OrganizerApplicationResponse,
  OrganizerApplicationStatus,
  SubmitOrganizerApplicationPayload,
} from "../types";

/** FR10: khách hàng gửi yêu cầu làm Ban tổ chức. 409 nếu đang có yêu cầu chờ duyệt. */
export function submitOrganizerApplication(
  payload: SubmitOrganizerApplicationPayload,
): Promise<OrganizerApplicationResponse> {
  return api<OrganizerApplicationResponse>("/organizer-applications", {
    method: "POST",
    body: JSON.stringify(payload),
  });
}

/** Các yêu cầu của tôi, mới nhất lên đầu. */
export function getMyOrganizerApplications(): Promise<OrganizerApplicationResponse[]> {
  return api<OrganizerApplicationResponse[]>("/organizer-applications/mine");
}

/** FR66: danh sách cho Admin, mặc định Chờ duyệt. */
export function getOrganizerApplicationsForReview(
  status?: OrganizerApplicationStatus,
): Promise<OrganizerApplicationResponse[]> {
  const query = status ? `?status=${encodeURIComponent(status)}` : "";
  return api<OrganizerApplicationResponse[]>(`/admin/organizer-applications${query}`);
}

export function approveOrganizerApplication(
  id: string,
  note?: string,
): Promise<OrganizerApplicationResponse> {
  return api<OrganizerApplicationResponse>(`/admin/organizer-applications/${id}/approve`, {
    method: "POST",
    body: JSON.stringify({ note: note?.trim() || null }),
  });
}

/** Lý do từ chối là bắt buộc. */
export function rejectOrganizerApplication(
  id: string,
  note: string,
): Promise<OrganizerApplicationResponse> {
  return api<OrganizerApplicationResponse>(`/admin/organizer-applications/${id}/reject`, {
    method: "POST",
    body: JSON.stringify({ note }),
  });
}
