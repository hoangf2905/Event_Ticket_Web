import { api } from "./api";
import type { ChatRequest, ChatResponse } from "../types";

/** Gửi câu hỏi tới trợ lý AI EventGO (POST /api/chat, hỗ trợ ẩn danh). */
export async function sendChatMessage(
  payload: ChatRequest,
): Promise<ChatResponse> {
  return api<ChatResponse>("/chat", {
    method: "POST",
    body: JSON.stringify(payload),
  });
}
