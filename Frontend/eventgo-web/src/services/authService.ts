import { api } from "./api";

export interface AuthUserResponse {
  id: string;
  fullName: string;
  email: string;
  phoneNumber?: string | null;
  systemRoles: string[];
  createdAt: string;
  /** Còn dùng mật khẩu tạm do Admin cấp (UC01 luồng 6C). */
  mustChangePassword?: boolean;
}

export interface UpdateProfilePayload {
  fullName: string;
  phoneNumber?: string | null;
}

export interface ChangePasswordPayload {
  currentPassword: string;
  newPassword: string;
  confirmPassword: string;
}

/** Token trong liên kết email tự xác định tài khoản nên không gửi email. */
export interface ResetPasswordPayload {
  token: string;
  newPassword: string;
  confirmPassword: string;
}

/** Thông tin tài khoản hiện tại, gồm vai hệ thống mới nhất. */
export function getCurrentUser(): Promise<AuthUserResponse> {
  return api<AuthUserResponse>("/auth/me");
}

/** Cập nhật thông tin hồ sơ cá nhân */
export function updateProfile(
  payload: UpdateProfilePayload,
): Promise<AuthUserResponse> {
  return api<AuthUserResponse>("/auth/me", {
    method: "PUT",
    body: JSON.stringify({
      fullName: payload.fullName.trim(),
      phoneNumber: payload.phoneNumber?.trim() || null,
    }),
  });
}

/** Đổi mật khẩu (Backend sẽ xoay SecurityStamp và vô hiệu hóa token cũ) */
export function changePassword(
  payload: ChangePasswordPayload,
): Promise<{ message: string }> {
  return api<{ message: string }>("/auth/change-password", {
    method: "POST",
    body: JSON.stringify(payload),
  });
}

/** Gửi yêu cầu đặt lại mật khẩu qua email */
export function forgotPassword(email: string): Promise<{ message: string }> {
  return api<{ message: string }>("/auth/forgot-password", {
    method: "POST",
    body: JSON.stringify({ email: email.trim() }),
  });
}

/** Đặt lại mật khẩu mới bằng token từ email */
export function resetPassword(
  payload: ResetPasswordPayload,
): Promise<{ message: string }> {
  return api<{ message: string }>("/auth/reset-password", {
    method: "POST",
    body: JSON.stringify({
      token: payload.token,
      newPassword: payload.newPassword,
      confirmPassword: payload.confirmPassword,
    }),
  });
}

/** Xác nhận email bằng token trong liên kết (FR07, UC01 luồng 6A). */
export function confirmEmail(token: string): Promise<{ message: string }> {
  return api<{ message: string }>("/auth/confirm-email", {
    method: "POST",
    body: JSON.stringify({ token }),
  });
}

/** Gửi lại liên kết xác nhận email; server luôn trả cùng một câu. */
export function resendConfirmation(email: string): Promise<{ message: string }> {
  return api<{ message: string }>("/auth/resend-confirmation", {
    method: "POST",
    body: JSON.stringify({ email: email.trim() }),
  });
}

export interface ExternalProvider {
  provider: "google" | "facebook";
  /** URL trang đăng nhập của nhà cung cấp, chưa có state. */
  authorizationUrl: string;
}

export interface ExternalAuthResponse {
  accessToken: string;
  refreshToken?: string;
  user: AuthUserResponse;
}

/** Nhà cung cấp đăng nhập mạng xã hội đã cấu hình ở backend. */
export function getExternalProviders(): Promise<ExternalProvider[]> {
  return api<ExternalProvider[]>("/auth/external/providers");
}

/** Gửi code Google/Facebook trả về để backend đổi lấy phiên EventGO. */
export function externalSignIn(
  provider: string,
  code: string,
): Promise<ExternalAuthResponse> {
  return api<ExternalAuthResponse>(`/auth/external/${encodeURIComponent(provider)}`, {
    method: "POST",
    body: JSON.stringify({ code }),
  });
}
