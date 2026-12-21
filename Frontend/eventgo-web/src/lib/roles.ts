import type { UserRole } from "../types";

/**
 * Vai hiển thị trên frontend lấy từ vai hệ thống của backend (BR12, BR13).
 * Không suy ra Ban tổ chức từ việc là thành viên tổ chức: chỉ tài khoản có
 * vai Organizer (đã được Admin duyệt) mới vào được khu quản lý sự kiện.
 */
export function roleFromSystemRoles(systemRoles?: string[] | null): UserRole {
  if (systemRoles?.includes("PlatformAdmin")) return "Admin";
  if (systemRoles?.includes("Organizer")) return "Organizer";
  return "Customer";
}

/** Trang tài khoản, mục đăng ký làm Ban tổ chức (FR10). */
export const ORGANIZER_APPLICATION_PATH = "/account#organizer-application";
