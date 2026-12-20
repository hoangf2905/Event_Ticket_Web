import { api, apiWithHeaders } from "./api";
import type {
  AdminAuditLogItem,
  HideEventResponse,
  ManagedEventResponse,
  AdminUserResponse,
  EventCategoryResponse,
} from "../types";

export interface CreateEventCategoryPayload {
  name: string;
  slug?: string;
  description?: string;
}

export interface UpdateEventCategoryPayload {
  name: string;
  slug: string;
  description?: string;
}

/** Lấy danh sách sự kiện theo trạng thái (default: PendingApproval) */
export function getEventsForReview(
  status?: string,
): Promise<ManagedEventResponse[]> {
  const query = status ? `?status=${encodeURIComponent(status)}` : "";
  return api<ManagedEventResponse[]>(`/platform-admin/events${query}`);
}

/** Số sự kiện đang chờ duyệt */
export function getPendingEventCount(): Promise<{ count: number }> {
  return api<{ count: number }>("/platform-admin/events/pending-count");
}

/** Duyệt sự kiện */
export function approveEvent(
  eventId: string,
  note?: string,
): Promise<ManagedEventResponse> {
  return api<ManagedEventResponse>(
    `/platform-admin/events/${eventId}/approve`,
    {
      method: "POST",
      body: JSON.stringify({ note: note ?? null }),
    },
  );
}

/** Từ chối sự kiện */
export function rejectEvent(
  eventId: string,
  note: string,
): Promise<ManagedEventResponse> {
  return api<ManagedEventResponse>(`/platform-admin/events/${eventId}/reject`, {
    method: "POST",
    body: JSON.stringify({ note }),
  });
}

/** Ẩn sự kiện vi phạm (FR67), bắt buộc có lý do */
export function hideEvent(
  eventId: string,
  note: string,
): Promise<HideEventResponse> {
  return api<HideEventResponse>(`/admin/events/${eventId}/hide`, {
    method: "POST",
    body: JSON.stringify({ note }),
  });
}

/** Tìm user theo email */
export function findUserByEmail(email: string): Promise<AdminUserResponse> {
  return api<AdminUserResponse>(
    `/platform-admin/users?email=${encodeURIComponent(email)}`,
  );
}

/** Gán vai trò hệ thống */
export function assignSystemRole(
  userId: string,
  role: string,
): Promise<AdminUserResponse> {
  return api<AdminUserResponse>(`/platform-admin/users/${userId}/system-role`, {
    method: "PUT",
    body: JSON.stringify({ role }),
  });
}

/** Khóa / mở khóa tài khoản */
export function updateAccountStatus(
  userId: string,
  isActive: boolean,
): Promise<AdminUserResponse> {
  return api<AdminUserResponse>(`/platform-admin/users/${userId}/status`, {
    method: "PUT",
    body: JSON.stringify({ isActive }),
  });
}

/** Lấy tất cả danh mục sự kiện (bao gồm cả danh mục đã ẩn) */
export function getAdminEventCategories(): Promise<EventCategoryResponse[]> {
  return api<EventCategoryResponse[]>("/event-categories?includeInactive=true");
}

/** Tạo danh mục sự kiện mới */
export function createEventCategory(
  payload: CreateEventCategoryPayload,
): Promise<EventCategoryResponse> {
  return api<EventCategoryResponse>("/event-categories", {
    method: "POST",
    body: JSON.stringify({
      name: payload.name.trim(),
      slug: payload.slug?.trim() || null,
      description: payload.description?.trim() || null,
    }),
  });
}

/** Cập nhật thông tin danh mục sự kiện */
export function updateEventCategory(
  id: string,
  payload: UpdateEventCategoryPayload,
): Promise<EventCategoryResponse> {
  return api<EventCategoryResponse>(`/event-categories/${id}`, {
    method: "PUT",
    body: JSON.stringify({
      name: payload.name.trim(),
      slug: payload.slug.trim(),
      description: payload.description?.trim() || null,
    }),
  });
}

/** Bật/tắt (hiện/ẩn) danh mục sự kiện */
export function updateEventCategoryStatus(
  id: string,
  isActive: boolean,
): Promise<EventCategoryResponse> {
  return api<EventCategoryResponse>(`/event-categories/${id}/status`, {
    method: "PATCH",
    body: JSON.stringify({ isActive }),
  });
}

export interface AuditLogQueryParams {
  actorUserId?: string;
  action?: string;
  targetType?: string;
  targetId?: string;
  /** Mã tra cứu request (header X-Correlation-Id) */
  correlationId?: string;
  /** ISO 8601 */
  from?: string;
  /** ISO 8601 */
  to?: string;
  page?: number;
  pageSize?: number;
}

/** Tra cứu nhật ký thao tác quản trị, mới nhất lên đầu (đọc header X-Total-Count) */
export async function getAuditLogs(
  params: AuditLogQueryParams = {},
): Promise<{ items: AdminAuditLogItem[]; totalCount: number }> {
  const qs = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && String(value).trim() !== "") {
      qs.set(key, String(value).trim());
    }
  }
  const query = qs.toString();
  const { data, headers } = await apiWithHeaders<AdminAuditLogItem[]>(
    `/admin/audit-logs${query ? `?${query}` : ""}`,
  );
  const total = Number.parseInt(headers.get("X-Total-Count") ?? "", 10);
  return {
    items: data,
    totalCount: Number.isFinite(total) && total >= 0 ? total : data.length,
  };
}
