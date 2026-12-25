// Xác nhận email khi đăng ký (FR07, UC01 luồng 6A).

/** Đăng nhập đúng mật khẩu nhưng chưa bấm link xác nhận trong email. */
export const EMAIL_NOT_CONFIRMED = "EMAIL_NOT_CONFIRMED";

/** Link xác nhận sai, hết hạn hoặc đã dùng. */
export const CONFIRM_TOKEN_INVALID = "CONFIRM_TOKEN_INVALID";

// Token server phát: 32 byte ngẫu nhiên, Base64Url không padding = 43 ký tự.
// Không import từ passwordReset: node --test cần đuôi .ts còn tsc thì không cho.
const TOKEN_PATTERN = /^[A-Za-z0-9_-]{43}$/;

/** Đọc token từ query của liên kết email; sai định dạng thì null. */
export function readConfirmToken(search: string): string | null {
  const token = new URLSearchParams(search).get("token")?.trim() ?? "";
  return TOKEN_PATTERN.test(token) ? token : null;
}

/** Lỗi API có mã `code` (ApiError.code) bằng mã cho trước. */
export function hasErrorCode(error: unknown, code: string): boolean {
  return (
    typeof error === "object" &&
    error !== null &&
    (error as { code?: unknown }).code === code
  );
}
