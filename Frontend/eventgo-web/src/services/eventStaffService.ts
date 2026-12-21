import { api } from "./api";
import type { EventStaffAssignmentResponse, StaffLookupResponse } from "../types";

/** Nhân viên check-in đã phân công cho sự kiện (UC20). */
export function getEventStaff(eventId: string): Promise<EventStaffAssignmentResponse[]> {
  return api<EventStaffAssignmentResponse[]>(`/events/${eventId}/staff`);
}

/** UC20 bước 3: tìm tài khoản Nhân viên check-in theo email trước khi phân công. */
export function lookupEventStaff(eventId: string, email: string): Promise<StaffLookupResponse> {
  return api<StaffLookupResponse>(
    `/events/${eventId}/staff/lookup?email=${encodeURIComponent(email.trim())}`,
  );
}

/** Phân công tài khoản Nhân viên check-in theo email, kèm ghi chú ca/cổng (UC20 bước 3–4). */
export function assignEventStaff(
  eventId: string,
  staffEmail: string,
  note?: string,
): Promise<EventStaffAssignmentResponse> {
  return api<EventStaffAssignmentResponse>(`/events/${eventId}/staff`, {
    method: "POST",
    body: JSON.stringify({ staffEmail: staffEmail.trim(), note: note?.trim() || null }),
  });
}

/** Thu hồi phân công. */
export function revokeEventStaff(eventId: string, assignmentId: string): Promise<void> {
  return api<void>(`/events/${eventId}/staff/${assignmentId}`, { method: "DELETE" });
}
