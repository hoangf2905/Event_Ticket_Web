import { api } from "./api";

export interface AuthUserResponse {
  id: string;
  fullName: string;
  email: string;
  phoneNumber?: string | null;
  systemRoles: string[];
  createdAt: string;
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
