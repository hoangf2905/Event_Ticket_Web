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

/**
 * Đồng bộ vai đã lưu ở trình duyệt với vai hệ thống trên server. Vai mới có
 * hiệu lực từ lần đăng nhập hoặc làm mới token kế tiếp (UC22 bước 6), nên gọi
 * khi mở ứng dụng và sau mỗi lần làm mới token. Không đọc được thì giữ nguyên.
 */
export async function syncRoleFromServer(
  fetchSystemRoles: () => Promise<string[] | null | undefined>,
  applyRole: (role: UserRole) => void,
): Promise<void> {
  let systemRoles: string[] | null | undefined;
  try {
    systemRoles = await fetchSystemRoles();
  } catch {
    return;
  }
  applyRole(roleFromSystemRoles(systemRoles));
}

/** Trang tài khoản, mục đăng ký làm Ban tổ chức (FR10). */
export const ORGANIZER_APPLICATION_PATH = "/account#organizer-application";
