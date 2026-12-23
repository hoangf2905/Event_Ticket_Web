// Chạy bằng: npm test (node --test, Node >= 22.18 tự bỏ kiểu TypeScript).
import { test } from "node:test";
import assert from "node:assert/strict";
import {
  SOCIAL_STATE_KEY,
  createState,
  readCallback,
  safeReturnTo,
  startSocialLogin,
} from "./socialLogin.ts";

function memoryStorage() {
  const data = new Map<string, string>();
  return {
    data,
    getItem: (key: string) => data.get(key) ?? null,
    setItem: (key: string, value: string) => void data.set(key, value),
    removeItem: (key: string) => void data.delete(key),
  };
}

const googleUrl =
  "https://accounts.google.com/o/oauth2/v2/auth?client_id=abc&redirect_uri=x&response_type=code";
const state = "S".repeat(43);

test("createState sinh 43 ký tự Base64Url, mỗi lần khác nhau", () => {
  const a = createState();
  const b = createState();
  assert.match(a, /^[A-Za-z0-9_-]{43}$/);
  assert.notEqual(a, b);
});

test("startSocialLogin thêm state vào URL và lưu để kiểm khi quay về", () => {
  const storage = memoryStorage();
  const url = new URL(startSocialLogin("google", googleUrl, "/account", storage, state));

  assert.equal(url.origin + url.pathname, "https://accounts.google.com/o/oauth2/v2/auth");
  assert.equal(url.searchParams.get("state"), state);
  assert.equal(url.searchParams.get("client_id"), "abc");
  assert.deepEqual(JSON.parse(storage.getItem(SOCIAL_STATE_KEY)!), {
    provider: "google",
    state,
    returnTo: "/account",
  });
});

test("readCallback nhận code khi state và provider khớp, chỉ một lần", () => {
  const storage = memoryStorage();
  startSocialLogin("facebook", "https://www.facebook.com/v23.0/dialog/oauth?client_id=1", "/", storage, state);

  assert.deepEqual(readCallback("facebook", `?code=the-code&state=${state}`, storage), {
    kind: "ok",
    code: "the-code",
    returnTo: "/",
  });
  assert.equal(storage.getItem(SOCIAL_STATE_KEY), null);
  // Tải lại trang: state đã dùng.
  assert.deepEqual(readCallback("facebook", `?code=the-code&state=${state}`, storage), { kind: "invalid" });
});

test("readCallback từ chối state sai, provider khác hoặc thiếu code", () => {
  for (const [provider, search] of [
    ["google", `?code=c&state=${"X".repeat(43)}`],
    ["facebook", `?code=c&state=${state}`],
    ["google", `?state=${state}`],
  ] as const) {
    const storage = memoryStorage();
    startSocialLogin("google", googleUrl, "/", storage, state);
    assert.deepEqual(readCallback(provider, search, storage), { kind: "invalid" });
    assert.equal(storage.getItem(SOCIAL_STATE_KEY), null);
  }

  assert.deepEqual(readCallback("google", `?code=c&state=${state}`, memoryStorage()), { kind: "invalid" });
});

test("readCallback báo hủy khi người dùng bấm Hủy ở trang Google/Facebook", () => {
  const storage = memoryStorage();
  startSocialLogin("facebook", googleUrl, "/", storage, state);
  assert.deepEqual(
    readCallback("facebook", `?error=access_denied&error_reason=user_denied&state=${state}`, storage),
    { kind: "cancelled" },
  );
  assert.equal(storage.getItem(SOCIAL_STATE_KEY), null);
});

test("safeReturnTo chỉ nhận đường dẫn nội bộ", () => {
  assert.equal(safeReturnTo("/account#tickets"), "/account#tickets");
  assert.equal(safeReturnTo("//evil.example"), "/");
  assert.equal(safeReturnTo("https://evil.example"), "/");
  assert.equal(safeReturnTo(undefined), "/");
});
