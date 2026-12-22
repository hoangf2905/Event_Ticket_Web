import type { ChatMessageDto, ChatRole, ChatSuggestedEventDto } from "../types";

export const CHAT_MAX_MESSAGE_LENGTH = 1000;
export const CHAT_MAX_HISTORY_MESSAGES = 10;
export const CHAT_MAX_HISTORY_CONTENT_LENGTH = 2000;

export const SUGGESTED_CHAT_QUESTIONS = [
  "Cuối tuần này có sự kiện nào đang mở bán?",
  "Hướng dẫn cách đặt vé và thanh toán VietQR",
  "Xem vé đã mua và mã QR check-in ở đâu?",
  "Chính sách hủy sự kiện của EventGO là gì?",
] as const;

export interface ChatTimelineItem {
  id: string;
  role: ChatRole;
  content: string;
  suggestedEvents?: ChatSuggestedEventDto[];
  isError?: boolean;
  /** Lưu câu hỏi gốc khi gặp lỗi để người dùng bấm Thử lại. */
  retryMessage?: string;
}

export function validateChatMessage(
  raw: string,
): { ok: true; value: string } | { ok: false; error: string } {
  const trimmed = raw.trim();
  if (!trimmed) {
    return { ok: false, error: "Vui lòng nhập nội dung câu hỏi." };
  }
  if (trimmed.length > CHAT_MAX_MESSAGE_LENGTH) {
    return {
      ok: false,
      error: `Nội dung câu hỏi tối đa ${CHAT_MAX_MESSAGE_LENGTH} ký tự.`,
    };
  }
  return { ok: true, value: trimmed };
}

/**
 * Chuẩn hóa lịch sử gửi lên API: bỏ tin nhắn lỗi/rỗng,
 * giữ tối đa 10 lượt gần nhất và cắt nội dung <= 2000 ký tự.
 */
export function buildChatHistory(
  messages: readonly ChatTimelineItem[],
): ChatMessageDto[] {
  return messages
    .filter((item) => !item.isError && item.content.trim().length > 0)
    .slice(-CHAT_MAX_HISTORY_MESSAGES)
    .map((item) => ({
      role: item.role,
      content: item.content.trim().slice(0, CHAT_MAX_HISTORY_CONTENT_LENGTH),
    }));
}

export function formatChatEventPrice(minPrice: number | null): string {
  if (minPrice === null || minPrice === undefined) {
    return "Xem chi tiết giá";
  }
  if (minPrice === 0) {
    return "Miễn phí";
  }
  return `Từ ${minPrice.toLocaleString("vi-VN")}đ`;
}

export function formatChatEventDate(iso: string): string {
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) {
    return "";
  }
  return new Intl.DateTimeFormat("vi-VN", {
    timeZone: "Asia/Ho_Chi_Minh",
    hour: "2-digit",
    minute: "2-digit",
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    hour12: false,
  })
    .format(date)
    .replace(",", " ·");
}
