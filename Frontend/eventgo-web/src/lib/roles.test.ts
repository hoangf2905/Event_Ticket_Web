// Chạy bằng: npm test (node --test, Node >= 22.18 tự bỏ kiểu TypeScript).
import { test } from "node:test";
import assert from "node:assert/strict";
import { homePathFor, roleFromSystemRoles, syncRoleFromServer } from "./roles.ts";

test("vai đã lưu là Organizer nhưng server chỉ còn Customer thì hạ về Customer", async () => {
  const applied: string[] = [];
  await syncRoleFromServer(
    async () => ["Customer"],
    (role) => applied.push(role),
  );
  assert.deepEqual(applied, ["Customer"]);
});

test("được Admin duyệt thì nhận vai Organizer từ server", async () => {
  const applied: string[] = [];
  await syncRoleFromServer(
    async () => ["Organizer"],
    (role) => applied.push(role),
  );
  assert.deepEqual(applied, ["Organizer"]);
});

test("Admin nền tảng giữ vai Admin", async () => {
  const applied: string[] = [];
  await syncRoleFromServer(
    async () => ["PlatformAdmin"],
    (role) => applied.push(role),
  );
  assert.deepEqual(applied, ["Admin"]);
});

test("không đọc được /auth/me thì giữ nguyên vai đã lưu", async () => {
  const applied: string[] = [];
  await syncRoleFromServer(
    async () => {
      throw new Error("network");
    },
    (role) => applied.push(role),
  );
  assert.deepEqual(applied, []);
});

test("tài khoản Nhân viên check-in nhận vai CheckInStaff (FR42)", () => {
  assert.equal(roleFromSystemRoles(["CheckInStaff"]), "CheckInStaff");
});

test("sau đăng nhập: phải đổi mật khẩu tạm trước mọi trang (UC01 6C)", () => {
  assert.equal(homePathFor("CheckInStaff", true), "/change-password");
  assert.equal(homePathFor("Admin", true), "/change-password");
});

test("sau đăng nhập: mỗi vai về trang chính của mình", () => {
  assert.equal(homePathFor("CheckInStaff", false), "/staff/check-in");
  assert.equal(homePathFor("Admin", false), "/admin");
  assert.equal(homePathFor("Organizer", false), "/organizer");
  assert.equal(homePathFor("Customer", false), "/");
});
