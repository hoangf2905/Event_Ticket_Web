import { api, apiWithHeaders } from "./api";
import type {
  EventResponse,
  SavedEventResponse,
  SavedEventStatusResponse,
  ManagedEventResponse,
  EventCategoryResponse,
  SaveEventRequest,
} from "../types";

export interface EventSearchParams {
  q?: string;
  categoryId?: string;
  city?: string;
  from?: string;
  to?: string;
  minPrice?: number;
  maxPrice?: number;
  page?: number;
  pageSize?: number;
}

export interface EventSearchResult {
  items: EventResponse[];
  totalCount: number;
  page: number;
  pageSize: number;
}

function buildEventSearchQuery(params: EventSearchParams = {}): string {
  const qs = new URLSearchParams();
  if (params.q?.trim()) qs.set("q", params.q.trim());
  if (params.categoryId) qs.set("categoryId", params.categoryId);
  if (params.city?.trim()) qs.set("city", params.city.trim());
  if (params.from) qs.set("from", params.from);
  if (params.to) qs.set("to", params.to);
  if (params.minPrice !== undefined && Number.isFinite(params.minPrice)) {
    qs.set("minPrice", String(params.minPrice));
  }
  if (params.maxPrice !== undefined && Number.isFinite(params.maxPrice)) {
    qs.set("maxPrice", String(params.maxPrice));
  }
  if (params.page !== undefined) qs.set("page", String(params.page));
  if (params.pageSize !== undefined) qs.set("pageSize", String(params.pageSize));
  const encoded = qs.toString();
  return encoded ? `?${encoded}` : "";
}

/** Tìm kiếm & phân trang sự kiện đã công khai (đọc header X-Total-Count) */
export async function searchPublishedEvents(
  params: EventSearchParams = {},
): Promise<EventSearchResult> {
  const page = params.page ?? 1;
  const pageSize = params.pageSize ?? 20;
  const { data, headers } = await apiWithHeaders<EventResponse[]>(
    `/events${buildEventSearchQuery(params)}`,
  );
  const rawTotal = headers.get("X-Total-Count");
  const parsedTotal = rawTotal !== null ? Number.parseInt(rawTotal, 10) : NaN;
  return {
    items: data,
    totalCount:
      Number.isFinite(parsedTotal) && parsedTotal >= 0
        ? parsedTotal
        : data.length,
    page,
    pageSize,
  };
}

/** Sự kiện đã được duyệt và còn diễn ra (public, no auth required) */
export function getPublishedEvents(
  params?: EventSearchParams,
): Promise<EventResponse[]> {
  return api<EventResponse[]>(`/events${buildEventSearchQuery(params)}`);
}

/** Chi tiết sự kiện đã được duyệt theo id */
export function getPublishedEventById(id: string): Promise<EventResponse> {
  return api<EventResponse>(`/events/${id}`);
}

/** Sự kiện tôi đang quản lý (Owner/Manager) */
export function getMyEvents(): Promise<ManagedEventResponse[]> {
  return api<ManagedEventResponse[]>("/events/mine");
}

/** Tạo sự kiện mới */
export function createEvent(
  data: SaveEventRequest,
): Promise<ManagedEventResponse> {
  return api<ManagedEventResponse>("/events", {
    method: "POST",
    body: JSON.stringify(data),
  });
}

/** Gửi duyệt sự kiện Nháp / Bị từ chối (FR18, UC14 3D) */
export function submitEvent(id: string): Promise<ManagedEventResponse> {
  return api<ManagedEventResponse>(`/events/${id}/submit`, { method: "POST" });
}

/** Công khai / xuất bản sự kiện đã được duyệt */
export function publishEvent(id: string): Promise<ManagedEventResponse> {
  return api<ManagedEventResponse>(`/events/${id}/publish`, {
    method: "POST",
  });
}

/** Tạm dừng bán vé (FR19): Published → Paused, ẩn khỏi trang chủ */
export function pauseEvent(id: string): Promise<ManagedEventResponse> {
  return api<ManagedEventResponse>(`/events/${id}/pause`, { method: "POST" });
}

/** Tiếp tục bán vé (FR19): Paused → Published */
export function resumeEvent(id: string): Promise<ManagedEventResponse> {
  return api<ManagedEventResponse>(`/events/${id}/resume`, { method: "POST" });
}

/**
 * Xóa hẳn sự kiện chưa có vé bán (FR20, UC14 3C). Đã có vé bán → 409
 * EVENT_HAS_SALES (dùng Hủy); đang có giữ chỗ → 409 EVENT_HAS_PENDING_ORDERS.
 */
export function deleteEvent(id: string): Promise<void> {
  return api<void>(`/events/${id}`, { method: "DELETE" });
}

/** Hủy sự kiện chưa kết thúc, chưa hủy (UC16) */
export function cancelEvent(
  id: string,
  reason?: string,
): Promise<ManagedEventResponse> {
  return api<ManagedEventResponse>(`/events/${id}/cancel`, {
    method: "POST",
    body: JSON.stringify({ reason: reason?.trim() || null }),
  });
}

/** Cập nhật sự kiện */
export function updateEvent(
  id: string,
  data: SaveEventRequest,
): Promise<ManagedEventResponse> {
  return api<ManagedEventResponse>(`/events/${id}`, {
    method: "PUT",
    body: JSON.stringify(data),
  });
}

/** Danh mục sự kiện */
export function getEventCategories(): Promise<EventCategoryResponse[]> {
  return api<EventCategoryResponse[]>("/event-categories");
}

/** Danh sách sự kiện đã lưu (yêu thích) của tôi */
export function getSavedEvents(): Promise<SavedEventResponse[]> {
  return api<SavedEventResponse[]>("/events/me/saved");
}

/** Lưu sự kiện vào danh sách yêu thích */
export function saveEvent(eventId: string): Promise<SavedEventStatusResponse> {
  return api<SavedEventStatusResponse>(`/events/${eventId}/save`, {
    method: "POST",
  });
}

/** Bỏ lưu sự kiện khỏi danh sách yêu thích */
export function unsaveEvent(eventId: string): Promise<void> {
  return api<void>(`/events/${eventId}/save`, {
    method: "DELETE",
  });
}
