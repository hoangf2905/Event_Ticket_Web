// Chạy bằng: npm test (node --test, Node >= 22.18 tự bỏ kiểu TypeScript).
import { test } from "node:test";
import assert from "node:assert/strict";
import {
  CHAT_MAX_HISTORY_CONTENT_LENGTH,
  CHAT_MAX_HISTORY_MESSAGES,
  CHAT_MAX_MESSAGE_LENGTH,
  buildChatHistory,
  formatChatEventDate,
  formatChatEventPrice,
  validateChatMessage,
} from "./chat.ts";

test("validateChatMessage từ chối chuỗi rỗng, toàn khoảng trắng và > 1000 ký tự", () => {
  assert.equal(validateChatMessage("").ok, false);
  assert.equal(validateChatMessage("   \n\t  ").ok, false);
  assert.equal(
    validateChatMessage("a".repeat(CHAT_MAX_MESSAGE_LENGTH + 1)).ok,
    false,
  );

  const valid = validateChatMessage("  Sự kiện cuối tuần này  ");
  assert.deepEqual(valid, { ok: true, value: "Sự kiện cuối tuần này" });
});

test("buildChatHistory bỏ tin nhắn lỗi/rỗng, giữ 10 lượt gần nhất và cắt độ dài tối đa 2000 ký tự", () => {
  const items = [
    { id: "e0", role: "assistant" as const, content: "Lỗi mạng", isError: true },
    { id: "empty", role: "user" as const, content: "   " },
    ...Array.from({ length: 12 }, (_, idx) => ({
      id: `m-${idx + 1}`,
      role: idx % 2 === 0 ? ("user" as const) : ("assistant" as const),
      content:
        idx === 11
          ? "x".repeat(CHAT_MAX_HISTORY_CONTENT_LENGTH + 50)
          : `Tin nhắn ${idx + 1}`,
    })),
  ];

  const history = buildChatHistory(items);

  assert.equal(history.length, CHAT_MAX_HISTORY_MESSAGES);
  assert.equal(history[0].content, "Tin nhắn 3");
  assert.equal(history[history.length - 1].content.length, CHAT_MAX_HISTORY_CONTENT_LENGTH);
  assert.equal(
    history.some((m) => m.content === "Lỗi mạng"),
    false,
  );
});

test("formatChatEventPrice định dạng đúng miễn phí, chưa có giá và giá từ", () => {
  assert.equal(formatChatEventPrice(null), "Xem chi tiết giá");
  assert.equal(formatChatEventPrice(0), "Miễn phí");
  assert.match(formatChatEventPrice(250000), /^Từ 250[.,]000đ$/);
});

test("formatChatEventDate trả chuỗi rỗng với ngày không hợp lệ và định dạng theo giờ Việt Nam", () => {
  assert.equal(formatChatEventDate("not-a-date"), "");
  const formatted = formatChatEventDate("2026-12-25T12:30:00Z");
  assert.match(formatted, /19:30/);
  assert.match(formatted, /25\/12\/2026/);
});
