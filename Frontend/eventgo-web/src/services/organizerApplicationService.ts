import { api, apiWithHeaders } from "./api";
import type {
  OrganizerApplicationResponse,
  OrganizerApplicationStatus,
  PagedResult,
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

/** FR66: một trang danh sách cho Admin (NFR10), tổng số lấy từ header X-Total-Count. */
export async function getOrganizerApplicationsForReview(
  status: OrganizerApplicationStatus,
  page: number,
  pageSize: number,
): Promise<PagedResult<OrganizerApplicationResponse>> {
  const query = new URLSearchParams({
    status,
    page: String(page),
    pageSize: String(pageSize),
  });
  const { data, headers } = await apiWithHeaders<OrganizerApplicationResponse[]>(
    `/admin/organizer-applications?${query}`,
  );
  return {
    items: data,
    totalCount: Number(headers.get("X-Total-Count") ?? data.length),
  };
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
