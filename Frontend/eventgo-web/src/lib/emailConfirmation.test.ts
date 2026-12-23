// Chạy bằng: npm test (node --test, Node >= 22.18 tự bỏ kiểu TypeScript).
import { test } from "node:test";
import assert from "node:assert/strict";
import {
  CONFIRM_TOKEN_INVALID,
  EMAIL_NOT_CONFIRMED,
  hasErrorCode,
  readConfirmToken,
} from "./emailConfirmation.ts";

const token = "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_AbCdE";

test("readConfirmToken chỉ nhận token 43 ký tự Base64Url", () => {
  assert.equal(readConfirmToken(`?token=${token}`), token);
  assert.equal(readConfirmToken(""), null);
  assert.equal(readConfirmToken("?token=abc"), null);
  assert.equal(readConfirmToken(`?token=${token}x`), null);
});

test("hasErrorCode đọc mã lỗi server", () => {
  assert.equal(hasErrorCode({ code: EMAIL_NOT_CONFIRMED }, EMAIL_NOT_CONFIRMED), true);
  assert.equal(hasErrorCode({ code: CONFIRM_TOKEN_INVALID }, EMAIL_NOT_CONFIRMED), false);
  assert.equal(hasErrorCode(new Error("x"), EMAIL_NOT_CONFIRMED), false);
  assert.equal(hasErrorCode(null, EMAIL_NOT_CONFIRMED), false);
});
