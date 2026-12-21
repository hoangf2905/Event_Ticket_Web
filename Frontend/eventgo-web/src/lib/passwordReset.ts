// Quên/đặt lại mật khẩu (UC03, OWASP Forgot Password Cheat Sheet).

/** UC03 3A: sau 60 giây mới được bấm "Gửi lại". Server cũng chặn như vậy. */
export const RESEND_COOLDOWN_SECONDS = 60;

/** Mã lỗi server khi liên kết sai, hết hạn hoặc đã dùng. */
export const RESET_TOKEN_INVALID = "RESET_TOKEN_INVALID";

// Token server phát: 32 byte ngẫu nhiên, Base64Url không padding = 43 ký tự.
const TOKEN_PATTERN = /^[A-Za-z0-9_-]{43}$/;

/** Đọc token từ query của liên kết email; sai định dạng thì null. */
export function readResetToken(search: string): string | null {
  const token = new URLSearchParams(search).get("token")?.trim() ?? "";
  return TOKEN_PATTERN.test(token) ? token : null;
}

/** Số giây còn phải chờ trước khi được gửi lại (0 = được gửi). */
export function resendSecondsLeft(sentAt: number, now: number): number {
  const elapsedSeconds = (now - sentAt) / 1000;
  return Math.max(0, Math.ceil(RESEND_COOLDOWN_SECONDS - elapsedSeconds));
}

/** Lỗi do liên kết không còn dùng được (cần yêu cầu liên kết mới). */
export function isResetTokenInvalid(error: unknown): boolean {
  return (
    typeof error === "object" &&
    error !== null &&
    (error as { code?: unknown }).code === RESET_TOKEN_INVALID
  );
}
