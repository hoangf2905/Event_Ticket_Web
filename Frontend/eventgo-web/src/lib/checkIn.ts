import type { TicketValidationResponse } from "../types";

/**
 * Kết quả một lượt quét để hiển thị cho Nhân viên check-in (UC21 bước 5 và ngoại lệ 1–7).
 * Lý do từ chối lấy từ mã lỗi server; nội dung chi tiết ưu tiên câu server trả về.
 */
export type ScanTone =
  | "success"
  | "used"
  | "invalid"
  | "wrong-event"
  | "outside-window"
  | "not-assigned"
  | "network";

export interface ScanOutcome {
  tone: ScanTone;
  title: string;
  detail?: string;
  ticket?: TicketValidationResponse;
}

/** Thân lỗi của API soát vé: { error: { code }, message, ... }. */
export interface CheckInErrorBody {
  error?: { code?: string };
  message?: string;
  reason?: string;
  window?: { opensAt: string; closesAt: string };
  ticket?: TicketValidationResponse | null;
}

/** Vé gửi lên: token QR quét được, hoặc mã vé nhập tay (FR45). */
export type TicketInput = { qrToken: string } | { ticketCode: string };

const vietnamTime = new Intl.DateTimeFormat("vi-VN", {
  timeZone: "Asia/Ho_Chi_Minh",
  hour: "2-digit",
  minute: "2-digit",
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
});

/** Giờ Việt Nam, dạng "19:00 21/12/2026". */
export function formatDateTime(iso: string): string {
  return vietnamTime.format(new Date(iso));
}

function ticketSummary(ticket: TicketValidationResponse): string {
  return `${ticket.ticketTypeName} · ${ticket.customerName}`;
}

export function outcomeFromSuccess(
  ticket: TicketValidationResponse,
  mode: "validate" | "checkin",
): ScanOutcome {
  return mode === "checkin"
    ? { tone: "success", title: "Hợp lệ", detail: ticketSummary(ticket), ticket }
    : {
        tone: "success",
        title: "Vé hợp lệ, chưa check-in",
        detail: ticketSummary(ticket),
        ticket,
      };
}

export function outcomeFromError(status: number, body: CheckInErrorBody | null): ScanOutcome {
  if (status === 0) {
    return {
      tone: "network",
      title: "Mất kết nối máy chủ",
      detail: "Vé chưa được xác nhận. Thử lại, hoặc nhập mã vé khi có mạng.",
    };
  }

  const ticket = body?.ticket ?? undefined;
  switch (body?.error?.code) {
    case "CHECK_IN_NOT_ASSIGNED":
      return {
        tone: "not-assigned",
        title: "Chưa được phân công",
        detail: "Bạn chưa được phân công soát vé cho sự kiện này.",
      };
    case "CHECK_IN_OUTSIDE_WINDOW":
      return {
        tone: "outside-window",
        title: "Ngoài thời gian check-in",
        detail: body.window
          ? `Thời gian check-in: ${formatDateTime(body.window.opensAt)} – ${formatDateTime(body.window.closesAt)}`
          : body.message,
      };
    case "TICKET_NOT_FOUND":
      return {
        tone: "invalid",
        title: "Không hợp lệ",
        detail: "Vé không tồn tại hoặc mã sai. Không cho vào.",
      };
    case "TICKET_WRONG_EVENT":
      return {
        tone: "wrong-event",
        title: "Sai sự kiện",
        detail: "Vé này không thuộc sự kiện đang soát. Không cho vào.",
      };
    case "TICKET_ALREADY_CHECKED_IN":
      return {
        tone: "used",
        title: "Không hợp lệ – đã sử dụng",
        detail: ticket?.checkedInAt
          ? `Đã check-in lúc ${formatDateTime(ticket.checkedInAt)}. Không cho vào.`
          : "Vé đã được check-in trước đó. Không cho vào.",
        ticket,
      };
    case "TICKET_NOT_VALID":
      return {
        tone: "invalid",
        title: "Không hợp lệ",
        detail: body.message ?? "Vé không dùng được.",
        ticket,
      };
    default:
      return {
        tone: "invalid",
        title: "Không xác thực được vé",
        detail: body?.message ?? `Yêu cầu thất bại (${status}).`,
      };
  }
}

/** Mã vé in trên vé có dạng TKT-…; chuỗi khác coi là token QR. */
export function ticketInputFromText(text: string): TicketInput | null {
  const value = text.trim();
  if (!value) return null;
  return /^tkt-/i.test(value) ? { ticketCode: value } : { qrToken: value };
}
