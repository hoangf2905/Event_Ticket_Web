import { api, apiWithHeaders } from "./api";
import { roleFromSystemRoles } from "../lib/roles";
import type {
  AdminAuditLogItem,
  AdminDashboardStatsResponse,
  AdminOrderDetailResponse,
  AdminOrderSummaryResponse,
  HideEventResponse,
  HealthCheckResponse,
  ManagedEventResponse,
  AdminUserResponse,
  CreateStaffAccountPayload,
  CreateStaffAccountResponse,
  EventCategoryResponse,
  OrganizerDashboardStatsResponse,
} from "../types";

/** Server trả systemRoles; trang quản lý dùng vai hiển thị suy từ đó. */
function withDisplayRole(user: AdminUserResponse): AdminUserResponse {
  return { ...user, role: roleFromSystemRoles(user.systemRoles) };
}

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

export interface AdminOrderQueryParams {
  orderCode?: string;
  email?: string;
  eventId?: string;
  eventTitle?: string;
  status?: string;
  from?: string;
  to?: string;
  page?: number;
  pageSize?: number;
}

/** Tra cứu đơn hàng & giao dịch toàn sàn cho Admin (GET /api/admin/orders, FR61) */
export async function getAdminOrders(
  params: AdminOrderQueryParams = {},
): Promise<{ items: AdminOrderSummaryResponse[]; totalCount: number }> {
  const qs = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && String(value).trim() !== "") {
      qs.set(key, String(value).trim());
    }
  }
  const query = qs.toString();
  const { data, headers } = await apiWithHeaders<AdminOrderSummaryResponse[]>(
    `/admin/orders${query ? `?${query}` : ""}`,
  );
  const total = Number.parseInt(headers.get("X-Total-Count") ?? "", 10);
  return {
    items: data,
    totalCount: Number.isFinite(total) && total >= 0 ? total : data.length,
  };
}

/** Chi tiết đơn hàng, thanh toán, vé và lịch sử trạng thái cho Admin */
export function getAdminOrderDetail(
  orderId: string,
): Promise<AdminOrderDetailResponse> {
  return api<AdminOrderDetailResponse>(`/admin/orders/${orderId}`);
}

/** Số liệu tổng quan toàn hệ thống cho Admin Dashboard (dữ liệu thật từ CSDL) */
export function getAdminDashboardStats(): Promise<AdminDashboardStatsResponse> {
  return api<AdminDashboardStatsResponse>("/admin/dashboard");
}

/** Số liệu tổng quan cho kênh Ban tổ chức (dữ liệu thật từ CSDL, giới hạn theo tổ chức) */
export function getOrganizerDashboardStats(): Promise<OrganizerDashboardStatsResponse> {
  return api<OrganizerDashboardStatsResponse>("/organizer/dashboard");
}

/** Trạng thái Backend API & Database */
export function getHealthStatus(): Promise<HealthCheckResponse> {
  return api<HealthCheckResponse>("/health");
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

export interface AdminUserListQueryParams {
  search?: string;
  role?: string;
  isActive?: boolean;
  page?: number;
  pageSize?: number;
}

/** Danh sách toàn bộ user đã đăng ký (mới nhất lên đầu, đọc header X-Total-Count) */
export async function getAdminUsers(
  params: AdminUserListQueryParams = {},
): Promise<{ items: AdminUserResponse[]; totalCount: number }> {
  const qs = new URLSearchParams();
  if (params.search?.trim()) qs.set("search", params.search.trim());
  if (params.role?.trim()) qs.set("role", params.role.trim());
  if (params.isActive !== undefined) qs.set("isActive", String(params.isActive));
  if (params.page !== undefined) qs.set("page", String(params.page));
  if (params.pageSize !== undefined) qs.set("pageSize", String(params.pageSize));
  const query = qs.toString();
  const { data, headers } = await apiWithHeaders<AdminUserResponse[]>(
    `/platform-admin/users/list${query ? `?${query}` : ""}`,
  );
  const total = Number.parseInt(headers.get("X-Total-Count") ?? "", 10);
  return {
    items: data.map(withDisplayRole),
    totalCount: Number.isFinite(total) && total >= 0 ? total : data.length,
  };
}

/** Tìm user theo email */
export async function findUserByEmail(email: string): Promise<AdminUserResponse> {
  return withDisplayRole(
    await api<AdminUserResponse>(
      `/platform-admin/users?email=${encodeURIComponent(email)}`,
    ),
  );
}

/**
 * Tạo tài khoản Nhân viên check-in hoặc Admin với mật khẩu tạm (UC22 luồng 4D, FR65).
 * Mật khẩu tạm chỉ có trong phản hồi này.
 */
export async function createStaffAccount(
  payload: CreateStaffAccountPayload,
): Promise<CreateStaffAccountResponse> {
  const created = await api<CreateStaffAccountResponse>("/platform-admin/users", {
    method: "POST",
    body: JSON.stringify({
      fullName: payload.fullName.trim(),
      email: payload.email.trim(),
      phoneNumber: payload.phoneNumber.trim(),
      role: payload.role,
    }),
  });
  return { ...created, user: withDisplayRole(created.user) };
}

/** Gán vai trò hệ thống */
export function assignSystemRole(
  userId: string,
  role: string,
): Promise<AdminUserResponse> {
  return api<AdminUserResponse>(`/platform-admin/users/${userId}/system-role`, {
    method: "PUT",
    body: JSON.stringify({ role }),
  }).then(withDisplayRole);
}

/** Khóa / mở khóa tài khoản */
export function updateAccountStatus(
  userId: string,
  isActive: boolean,
): Promise<AdminUserResponse> {
  return api<AdminUserResponse>(`/platform-admin/users/${userId}/status`, {
    method: "PUT",
    body: JSON.stringify({ isActive }),
  }).then(withDisplayRole);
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
