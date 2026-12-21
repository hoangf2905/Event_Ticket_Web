import { api } from "./api";
import type { TicketInput } from "../lib/checkIn";
import type {
  CheckInEventResponse,
  CheckInStatsResponse,
  TicketResponse,
  TicketValidationResponse,
} from "../types";

/** Lấy danh sách vé của tôi */
export function getMyTickets(): Promise<TicketResponse[]> {
  return api<TicketResponse[]>("/tickets/mine");
}

/** Sự kiện Nhân viên check-in đang được phân công (UC21 bước 1). */
export function getMyCheckInEvents(): Promise<CheckInEventResponse[]> {
  return api<CheckInEventResponse[]>("/check-in/my-events");
}

/** Tra cứu vé theo QR hoặc mã vé, không ghi nhận check-in. */
export function validateTicket(
  eventId: string,
  input: TicketInput,
): Promise<TicketValidationResponse> {
  return api<TicketValidationResponse>(`/events/${eventId}/check-in/validate`, {
    method: "POST",
    body: JSON.stringify(input),
  });
}

/** Check-in vé tại cổng (UC21 bước 4). */
export function checkInTicket(
  eventId: string,
  input: TicketInput,
  gateName?: string,
): Promise<TicketValidationResponse> {
  return api<TicketValidationResponse>(`/events/${eventId}/check-in`, {
    method: "POST",
    body: JSON.stringify({ ...input, gateName: gateName?.trim() || null }),
  });
}

/** FR47: số vé đã check-in so với đã bán. */
export function getCheckInStats(eventId: string): Promise<CheckInStatsResponse> {
  return api<CheckInStatsResponse>(`/events/${eventId}/check-in/stats`);
}
