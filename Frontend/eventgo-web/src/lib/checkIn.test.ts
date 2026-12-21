// Chạy bằng: npm test (node --test, Node >= 22.18 tự bỏ kiểu TypeScript).
import { test } from "node:test";
import assert from "node:assert/strict";
import { formatDateTime, outcomeFromError, outcomeFromSuccess, ticketInputFromText } from "./checkIn.ts";

const ticket = {
  ticketId: "t1",
  ticketCode: "TKT-ABCD-EFGH-JKMN",
  eventId: "e1",
  eventTitle: "Đêm nhạc",
  ticketTypeName: "VIP",
  status: "Used",
  isCheckedIn: true,
  checkedInAt: "2026-12-21T12:00:00Z",
  customerName: "Trần Thị Khách",
  customerEmail: "cu***@example.com",
};

test("giờ hiển thị theo giờ Việt Nam", () => {
  assert.equal(formatDateTime("2026-12-21T12:00:00Z"), "19:00 21/12/2026");
});

test("check-in thành công: Hợp lệ kèm hạng vé và tên khách (UC21 bước 5)", () => {
  const outcome = outcomeFromSuccess(ticket, "checkin");
  assert.equal(outcome.tone, "success");
  assert.equal(outcome.title, "Hợp lệ");
  assert.match(outcome.detail ?? "", /VIP/);
  assert.match(outcome.detail ?? "", /Trần Thị Khách/);
});

test("vé đã dùng: Không hợp lệ – đã sử dụng kèm thời điểm trước (UC21 ngoại lệ 1)", () => {
  const outcome = outcomeFromError(409, {
    error: { code: "TICKET_ALREADY_CHECKED_IN" },
    message: "Không hợp lệ – đã sử dụng.",
    ticket,
  });
  assert.equal(outcome.tone, "used");
  assert.equal(outcome.title, "Không hợp lệ – đã sử dụng");
  assert.match(outcome.detail ?? "", /19:00 21\/12\/2026/);
});

test("vé giả: Không hợp lệ (UC21 ngoại lệ 2)", () => {
  const outcome = outcomeFromError(404, { error: { code: "TICKET_NOT_FOUND" }, message: "x" });
  assert.equal(outcome.tone, "invalid");
  assert.equal(outcome.title, "Không hợp lệ");
});

test("vé của sự kiện khác: Sai sự kiện (UC21 ngoại lệ 3)", () => {
  const outcome = outcomeFromError(422, { error: { code: "TICKET_WRONG_EVENT" }, message: "x" });
  assert.equal(outcome.tone, "wrong-event");
  assert.equal(outcome.title, "Sai sự kiện");
});

test("vé hủy/hoàn tiền: từ chối và nêu lý do từ server (UC21 ngoại lệ 4)", () => {
  const outcome = outcomeFromError(422, {
    error: { code: "TICKET_NOT_VALID" },
    message: "Không hợp lệ: đơn hàng đã được hoàn tiền.",
    reason: "ORDER_REFUNDED",
  });
  assert.equal(outcome.tone, "invalid");
  assert.equal(outcome.detail, "Không hợp lệ: đơn hàng đã được hoàn tiền.");
});

test("ngoài giờ: hiện khoảng thời gian cho phép (UC21 ngoại lệ 5)", () => {
  const outcome = outcomeFromError(422, {
    error: { code: "CHECK_IN_OUTSIDE_WINDOW" },
    message: "Ngoài thời gian check-in của sự kiện.",
    window: { opensAt: "2026-12-21T10:00:00Z", closesAt: "2026-12-21T16:00:00Z" },
  });
  assert.equal(outcome.tone, "outside-window");
  assert.match(outcome.detail ?? "", /17:00 21\/12\/2026/);
  assert.match(outcome.detail ?? "", /23:00 21\/12\/2026/);
});

test("chưa được phân công: từ chối truy cập (UC21 ngoại lệ 6)", () => {
  const outcome = outcomeFromError(403, { error: { code: "CHECK_IN_NOT_ASSIGNED" }, message: "x" });
  assert.equal(outcome.tone, "not-assigned");
});

test("mất kết nối: không xác nhận vé, nhắc thử lại (UC21 ngoại lệ 7)", () => {
  const outcome = outcomeFromError(0, null);
  assert.equal(outcome.tone, "network");
  assert.match(outcome.detail ?? "", /chưa được xác nhận/i);
});

test("ô nhập: chuỗi dạng TKT- là mã vé thủ công, còn lại là token QR (FR45)", () => {
  assert.deepEqual(ticketInputFromText("  tkt-abcd-efgh-jkmn "), { ticketCode: "tkt-abcd-efgh-jkmn" });
  assert.deepEqual(ticketInputFromText("qr-token-xyz"), { qrToken: "qr-token-xyz" });
  assert.equal(ticketInputFromText("   "), null);
});
