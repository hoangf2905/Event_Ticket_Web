// Chạy bằng: npm test (node --test, Node >= 22.18 tự bỏ kiểu TypeScript).
import { test } from "node:test";
import assert from "node:assert/strict";
import {
  RESEND_COOLDOWN_SECONDS,
  isResetTokenInvalid,
  readResetToken,
  resendSecondsLeft,
} from "./passwordReset.ts";

const token = "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_AbCdE";

test("readResetToken chỉ nhận token 43 ký tự Base64Url", () => {
  assert.equal(readResetToken(`?token=${token}`), token);
  assert.equal(readResetToken(`?token=${token}&utm=1`), token);
  assert.equal(readResetToken(""), null);
  assert.equal(readResetToken("?token="), null);
  assert.equal(readResetToken("?token=abc"), null);
  assert.equal(readResetToken(`?token=${token}x`), null);
  assert.equal(readResetToken(`?token=${token.slice(0, 42)}+`), null);
  // Liên kết cũ có email: vẫn đọc được token, email bị bỏ qua.
  assert.equal(readResetToken(`?email=a%40b.c&token=${token}`), token);
});

test("resendSecondsLeft đếm ngược 60 giây kể từ lần gửi", () => {
  const sentAt = 1_000_000;
  assert.equal(RESEND_COOLDOWN_SECONDS, 60);
  assert.equal(resendSecondsLeft(sentAt, sentAt), 60);
  assert.equal(resendSecondsLeft(sentAt, sentAt + 30_000), 30);
  assert.equal(resendSecondsLeft(sentAt, sentAt + 59_500), 1);
  assert.equal(resendSecondsLeft(sentAt, sentAt + 60_000), 0);
  assert.equal(resendSecondsLeft(sentAt, sentAt + 90_000), 0);
});

test("isResetTokenInvalid nhận ra mã lỗi RESET_TOKEN_INVALID", () => {
  assert.equal(isResetTokenInvalid({ code: "RESET_TOKEN_INVALID" }), true);
  assert.equal(isResetTokenInvalid({ code: "OTHER" }), false);
  assert.equal(isResetTokenInvalid(new Error("x")), false);
  assert.equal(isResetTokenInvalid(null), false);
});
