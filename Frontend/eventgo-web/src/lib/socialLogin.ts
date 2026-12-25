/**
 * Đăng nhập Google/Facebook bằng luồng chuyển trang OAuth.
 * Trước khi rời trang: sinh `state` ngẫu nhiên, lưu sessionStorage. Khi quay về
 * /auth/callback/:provider: so khớp `state` (dùng một lần) rồi mới gửi `code` cho backend.
 */

export type SocialProvider = "google" | "facebook";

export const SOCIAL_STATE_KEY = "eventgo_social_login";

export interface StateStorage {
  getItem(key: string): string | null;
  setItem(key: string, value: string): void;
  removeItem(key: string): void;
}

export type SocialCallbackResult =
  | { kind: "ok"; code: string; returnTo: string }
  | { kind: "cancelled" }
  | { kind: "invalid" };

interface SavedState {
  provider: string;
  state: string;
  returnTo: string;
}

export function createState(): string {
  const bytes = new Uint8Array(32);
  crypto.getRandomValues(bytes);
  let binary = "";
  for (const byte of bytes) binary += String.fromCharCode(byte);
  return btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

/** Chỉ cho quay về đường dẫn nội bộ, tránh chuyển hướng ra trang lạ. */
export function safeReturnTo(path: string | null | undefined): string {
  return path && path.startsWith("/") && !path.startsWith("//") && !path.startsWith("/\\")
    ? path
    : "/";
}

/** Lưu state và trả URL ủy quyền (đã thêm state) để chuyển trình duyệt sang. */
export function startSocialLogin(
  provider: SocialProvider,
  authorizationUrl: string,
  returnTo: string,
  storage: StateStorage,
  state: string = createState(),
): string {
  const saved: SavedState = { provider, state, returnTo: safeReturnTo(returnTo) };
  storage.setItem(SOCIAL_STATE_KEY, JSON.stringify(saved));
  const url = new URL(authorizationUrl);
  url.searchParams.set("state", state);
  return url.toString();
}

function takeSaved(storage: StateStorage): SavedState | null {
  const raw = storage.getItem(SOCIAL_STATE_KEY);
  storage.removeItem(SOCIAL_STATE_KEY);
  if (!raw) return null;
  try {
    const parsed = JSON.parse(raw) as Partial<SavedState>;
    return typeof parsed.provider === "string" && typeof parsed.state === "string"
      ? { provider: parsed.provider, state: parsed.state, returnTo: safeReturnTo(parsed.returnTo) }
      : null;
  } catch {
    return null;
  }
}

/** Đọc kết quả nhà cung cấp trả về. State bị xóa ngay, nên tải lại trang sẽ là "invalid". */
export function readCallback(
  provider: string,
  search: string,
  storage: StateStorage,
): SocialCallbackResult {
  const params = new URLSearchParams(search);
  const saved = takeSaved(storage);

  if (params.get("error") === "access_denied") return { kind: "cancelled" };

  const code = params.get("code");
  if (!saved || !code || saved.provider !== provider || params.get("state") !== saved.state) {
    return { kind: "invalid" };
  }

  return { kind: "ok", code, returnTo: saved.returnTo };
}
