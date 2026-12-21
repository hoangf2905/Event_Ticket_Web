import type { OrganizerApplicationResponse } from "../types";

type ApplicationState = Pick<OrganizerApplicationResponse, "status" | "applicantSystemRoles">;

/**
 * Mục "Đăng ký làm Ban tổ chức" hiện gì theo yêu cầu mới nhất (FR10, UC04 luồng 3B).
 * - form: chưa từng gửi;
 * - pending: đang chờ duyệt (UC04 ngoại lệ 4: không gửi trùng);
 * - approved: đã duyệt và server đã có vai Organizer, cho vào kênh BTC;
 * - revoked: từng được duyệt nhưng Admin đã đổi vai về Khách hàng, cho gửi lại;
 * - rejected: bị từ chối, hiện lý do và cho gửi lại.
 */
export type ApplicationView = "form" | "pending" | "approved" | "revoked" | "rejected";

export function applicationView(latest: ApplicationState | null): ApplicationView {
  if (!latest) return "form";
  if (latest.status === "Pending") return "pending";
  if (latest.status === "Rejected") return "rejected";
  return latest.applicantSystemRoles.includes("Organizer") ? "approved" : "revoked";
}

/** Nhãn cho Admin khi người nộp đã có vai khác Khách hàng (BR12: mỗi tài khoản một vai). */
export function applicantRoleBadge(systemRoles: string[]): string | null {
  if (systemRoles.includes("PlatformAdmin")) return "Đã là Admin";
  if (systemRoles.includes("Organizer")) return "Đã là Ban tổ chức";
  if (systemRoles.includes("CheckInStaff")) return "Đã là Nhân viên check-in";
  return null;
}

/**
 * Duyệt gán vai Ban tổ chức nên không áp dụng cho tài khoản Admin hay Nhân viên
 * check-in (BR12: mỗi tài khoản một vai; server cũng từ chối).
 */
export function canApprove(application: ApplicationState): boolean {
  return (
    application.status === "Pending" &&
    !application.applicantSystemRoles.includes("PlatformAdmin") &&
    !application.applicantSystemRoles.includes("CheckInStaff")
  );
}

export function totalPages(totalCount: number, pageSize: number): number {
  return Math.max(1, Math.ceil(totalCount / pageSize));
}
