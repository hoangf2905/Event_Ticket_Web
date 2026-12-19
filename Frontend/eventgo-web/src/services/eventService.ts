import { api } from "./api";
import type {
  EventResponse,
  SavedEventResponse,
  SavedEventStatusResponse,
  ManagedEventResponse,
  EventCategoryResponse,
  SaveEventRequest,
} from "../types";

/** Sự kiện đã được duyệt và còn diễn ra (public, no auth required) */
export function getPublishedEvents(): Promise<EventResponse[]> {
  return api<EventResponse[]>("/events");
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

/** Công khai / xuất bản sự kiện đã được duyệt */
export function publishEvent(id: string): Promise<ManagedEventResponse> {
  return api<ManagedEventResponse>(`/events/${id}/publish`, {
    method: "POST",
  });
}

/** Hủy sự kiện (Draft/Approved/Published) */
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
