// Chạy bằng: npm test
import { test } from "node:test";
import assert from "node:assert/strict";
import {
  applicantRoleBadge,
  applicationView,
  canApprove,
  totalPages,
} from "./organizerApplications.ts";

const base = {
  status: "Pending" as const,
  applicantSystemRoles: ["Customer"],
};

test("chưa có yêu cầu thì hiện form", () => {
  assert.equal(applicationView(null), "form");
});

test("đang chờ duyệt thì hiện trạng thái chờ", () => {
  assert.equal(applicationView(base), "pending");
});

test("được duyệt và server đã có vai Organizer thì cho vào kênh BTC", () => {
  assert.equal(
    applicationView({ status: "Approved", applicantSystemRoles: ["Organizer"] }),
    "approved",
  );
});

test("được duyệt nhưng sau đó bị Admin hạ về Khách hàng thì cho gửi lại", () => {
  assert.equal(
    applicationView({ status: "Approved", applicantSystemRoles: ["Customer"] }),
    "revoked",
  );
});

test("bị từ chối thì hiện lý do và form gửi lại", () => {
  assert.equal(
    applicationView({ status: "Rejected", applicantSystemRoles: ["Customer"] }),
    "rejected",
  );
});

test("Admin thấy người nộp đã là Admin hoặc BTC", () => {
  assert.equal(applicantRoleBadge(["Customer"]), null);
  assert.equal(applicantRoleBadge(["PlatformAdmin"]), "Đã là Admin");
  assert.equal(applicantRoleBadge(["Organizer"]), "Đã là Ban tổ chức");
});

test("không duyệt được yêu cầu của tài khoản Admin (BR12) hay yêu cầu đã xử lý", () => {
  assert.equal(canApprove(base), true);
  assert.equal(canApprove({ ...base, applicantSystemRoles: ["Organizer"] }), true);
  assert.equal(canApprove({ ...base, applicantSystemRoles: ["PlatformAdmin"] }), false);
  assert.equal(canApprove({ ...base, status: "Approved" }), false);
});

test("số trang tối thiểu là 1", () => {
  assert.equal(totalPages(0, 20), 1);
  assert.equal(totalPages(20, 20), 1);
  assert.equal(totalPages(21, 20), 2);
});

test("người nộp đã là Nhân viên check-in: có nhãn và không duyệt được (BR12)", () => {
  assert.equal(applicantRoleBadge(["CheckInStaff"]), "Đã là Nhân viên check-in");
  assert.equal(
    canApprove({ status: "Pending", applicantSystemRoles: ["CheckInStaff"] }),
    false,
  );
});
