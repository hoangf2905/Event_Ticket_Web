import { useState, type FormEvent } from "react";
import {
  UserCheck,
  ShieldAlert,
  Search,
  Loader2,
  AlertCircle,
  Copy,
  KeyRound,
  UserPlus,
} from "lucide-react";
import {
  findUserByEmail,
  updateAccountStatus,
  assignSystemRole,
  createStaffAccount,
} from "../../services/adminService";
import type {
  AdminUserResponse,
  CreateStaffAccountResponse,
  StaffAccountRole,
  UserRole,
} from "../../types";

const ROLE_LABELS: Record<UserRole, string> = {
  Admin: "Admin",
  Organizer: "Ban tổ chức",
  CheckInStaff: "Nhân viên check-in",
  Customer: "Khách hàng",
};

const ROLE_BADGE: Record<UserRole, string> = {
  Admin: "bg-red-500/10 text-red-400 border border-red-500/20",
  Organizer: "bg-emerald-500/10 text-emerald-400 border border-emerald-500/20",
  CheckInStaff: "bg-amber-500/10 text-amber-400 border border-amber-500/20",
  Customer: "bg-blue-500/10 text-blue-400 border border-blue-500/20",
};

import {
  emailSchema,
  PHONE_ERROR_MESSAGE,
  PHONE_REGEX,
} from "../../schemas/authSchemas";

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

function formatDate(dateStr: string): string {
  const d = new Date(dateStr);
  return `${d.getDate().toString().padStart(2, "0")}.${(d.getMonth() + 1).toString().padStart(2, "0")}.${d.getFullYear()}`;
}

export const UserManagementPage = () => {
  const [searchEmail, setSearchEmail] = useState("");
  const [searchResult, setSearchResult] = useState<AdminUserResponse | null>(
    null,
  );
  const [searching, setSearching] = useState(false);
  const [searchError, setSearchError] = useState<string | null>(null);
  const [processingId, setProcessingId] = useState<string | null>(null);
  const [actionMessage, setActionMessage] = useState<string | null>(null);

  // UC22 luồng 4D, FR65: tạo tài khoản Nhân viên check-in/Admin với mật khẩu tạm.
  const [newFullName, setNewFullName] = useState("");
  const [newEmail, setNewEmail] = useState("");
  const [newPhone, setNewPhone] = useState("");
  const [newRole, setNewRole] = useState<StaffAccountRole>("CheckInStaff");
  const [creating, setCreating] = useState(false);
  const [createError, setCreateError] = useState<string | null>(null);
  const [createFieldErrors, setCreateFieldErrors] = useState<{
    fullName?: string;
    email?: string;
    phone?: string;
  }>({});
  const [createTouched, setCreateTouched] = useState<{
    fullName?: boolean;
    email?: boolean;
    phone?: boolean;
  }>({});
  const [created, setCreated] = useState<CreateStaffAccountResponse | null>(null);
  const [copied, setCopied] = useState(false);

  const validateStaffField = (
    field: "fullName" | "email" | "phone",
    value: string,
  ): string | undefined => {
    if (field === "fullName") {
      const trimmed = value.trim();
      if (!trimmed) return "Vui lòng nhập họ tên.";
      if (trimmed.length < 2 || trimmed.length > 150) {
        return "Họ tên có từ 2 đến 150 ký tự.";
      }
      return undefined;
    }
    if (field === "email") {
      const res = emailSchema.safeParse(value);
      return res.success ? undefined : res.error.issues[0]?.message;
    }
    const trimmed = value.trim();
    if (!trimmed) return "Vui lòng nhập số điện thoại.";
    return PHONE_REGEX.test(trimmed) ? undefined : PHONE_ERROR_MESSAGE;
  };

  const handleStaffBlur = (
    field: "fullName" | "email" | "phone",
    value: string,
  ) => {
    setCreateTouched((prev) => ({ ...prev, [field]: true }));
    setCreateFieldErrors((prev) => ({
      ...prev,
      [field]: validateStaffField(field, value),
    }));
  };

  const handleStaffChange = (
    field: "fullName" | "email" | "phone",
    value: string,
    setter: (v: string) => void,
  ) => {
    setter(value);
    if (createTouched[field]) {
      setCreateFieldErrors((prev) => ({
        ...prev,
        [field]: validateStaffField(field, value),
      }));
    }
  };

  const handleCreate = async (e: FormEvent) => {
    e.preventDefault();
    setCreateError(null);
    const nextErrors = {
      fullName: validateStaffField("fullName", newFullName),
      email: validateStaffField("email", newEmail),
      phone: validateStaffField("phone", newPhone),
    };
    if (nextErrors.fullName || nextErrors.email || nextErrors.phone) {
      setCreateTouched({ fullName: true, email: true, phone: true });
      setCreateFieldErrors(nextErrors);
      return;
    }
    setCreateFieldErrors({});
    const fullName = newFullName.trim();
    setCreating(true);
    try {
      const result = await createStaffAccount({
        fullName,
        email: newEmail.trim(),
        phoneNumber: newPhone.trim(),
        role: newRole,
      });
      setCreated(result);
      setCopied(false);
      setNewFullName("");
      setNewEmail("");
      setNewPhone("");
      setCreateTouched({});
    } catch (err: unknown) {
      const error = err as { message?: string; status?: number };
      setCreateError(
        error.status === 409
          ? (error.message ?? "Email này đã có tài khoản.")
          : (error.message ?? "Không tạo được tài khoản."),
      );
    } finally {
      setCreating(false);
    }
  };

  const handleCopy = async () => {
    if (!created) return;
    try {
      await navigator.clipboard.writeText(created.temporaryPassword);
      setCopied(true);
    } catch {
      setCopied(false);
    }
  };

  const handleSearch = async () => {
    if (!searchEmail.trim()) return;
    setSearching(true);
    setSearchError(null);
    setSearchResult(null);
    setActionMessage(null);
    try {
      const user = await findUserByEmail(searchEmail.trim());
      setSearchResult(user);
    } catch (err: unknown) {
      const e = err as { message?: string; status?: number };
      setSearchError(
        e.status === 404
          ? "Không tìm thấy tài khoản với email này."
          : (e.message ?? "Đã có lỗi xảy ra."),
      );
    } finally {
      setSearching(false);
    }
  };

  const handleToggleStatus = async (user: AdminUserResponse) => {
    setProcessingId(user.id);
    setActionMessage(null);
    try {
      const updated = await updateAccountStatus(user.id, !user.isActive);
      setSearchResult(updated);
      setActionMessage(
        updated.isActive ? "✓ Đã mở khóa tài khoản." : "✓ Đã khóa tài khoản.",
      );
    } catch (err: unknown) {
      setActionMessage((err as { message?: string })?.message ?? "Thao tác thất bại.");
    } finally {
      setProcessingId(null);
    }
  };

  const handleAssignRole = async (user: AdminUserResponse, role: string) => {
    setProcessingId(user.id);
    setActionMessage(null);
    try {
      const updated = await assignSystemRole(user.id, role);
      setSearchResult(updated);
      setActionMessage(`✓ Đã gán vai trò ${ROLE_LABELS[updated.role]} thành công.`);
    } catch (err: unknown) {
      setActionMessage((err as { message?: string })?.message ?? "Thao tác thất bại.");
    } finally {
      setProcessingId(null);
    }
  };

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-bold text-white">Quản lý người dùng</h1>
        <p className="text-xs text-slate-400 mt-1">
          Tìm tài khoản theo email, thay đổi vai trò và trạng thái
        </p>
      </div>

      {/* Search */}
      <div className="bg-[#141A1E] border border-slate-800 rounded-2xl p-6 space-y-4">
        <h2 className="text-sm font-bold text-white">Tìm tài khoản theo email</h2>
        <div className="flex gap-2">
          <div className="relative flex-1">
            <Search className="w-4 h-4 text-slate-400 absolute left-3 top-2.5" />
            <input
              type="email"
              value={searchEmail}
              onChange={(e) => setSearchEmail(e.target.value)}
              onKeyDown={(e) => e.key === "Enter" && handleSearch()}
              placeholder="user@example.com"
              className="w-full bg-slate-900 border border-slate-700 rounded-xl pl-9 pr-3.5 py-2 text-xs text-white focus:outline-none focus:border-emerald-500"
            />
          </div>
          <button
            onClick={handleSearch}
            disabled={searching || !searchEmail.trim()}
            className="px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors disabled:opacity-50 flex items-center gap-2"
          >
            {searching && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
            Tìm kiếm
          </button>
        </div>

        {searchError && (
          <div className="flex items-center gap-2 text-red-400 text-xs">
            <AlertCircle className="w-4 h-4" />
            <span>{searchError}</span>
          </div>
        )}

        {actionMessage && (
          <p
            className={`text-xs ${actionMessage.startsWith("✓") ? "text-emerald-400" : "text-red-400"}`}
          >
            {actionMessage}
          </p>
        )}

        {/* Result */}
        {searchResult && (
          <div className="bg-slate-900/60 border border-slate-700 rounded-xl p-5 space-y-4">
            <div className="flex flex-col sm:flex-row justify-between gap-4">
              <div className="space-y-1">
                <p className="text-base font-bold text-white">
                  {searchResult.fullName}
                </p>
                <p className="text-xs text-slate-400">{searchResult.email}</p>
                <p className="text-xs text-slate-500">
                  Tham gia:{" "}
                  {searchResult.createdAt
                    ? formatDate(searchResult.createdAt)
                    : "—"}
                </p>
              </div>
              <div className="flex flex-col items-start sm:items-end gap-2">
                <span
                  className={`px-2.5 py-0.5 rounded-full text-[10px] font-bold ${ROLE_BADGE[searchResult.role]}`}
                >
                  {ROLE_LABELS[searchResult.role]}
                </span>
                {searchResult.mustChangePassword && (
                  <span className="text-[10px] text-amber-400">Chưa đổi mật khẩu tạm</span>
                )}
                <span
                  className={`text-[10px] font-semibold ${
                    searchResult.isActive ? "text-emerald-400" : "text-red-400"
                  }`}
                >
                  {searchResult.isActive ? "Hoạt động" : "Bị khóa"}
                </span>
              </div>
            </div>

            {/* Actions */}
            <div className="flex flex-wrap gap-2 pt-2 border-t border-slate-800">
              {/* Toggle status */}
              {searchResult.role !== "Admin" && (
                <button
                  disabled={processingId === searchResult.id}
                  onClick={() => handleToggleStatus(searchResult)}
                  className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold transition-colors disabled:opacity-50 ${
                    searchResult.isActive
                      ? "bg-red-500/10 text-red-400 hover:bg-red-500/20 border border-red-500/20"
                      : "bg-emerald-500/10 text-emerald-400 hover:bg-emerald-500/20 border border-emerald-500/20"
                  }`}
                >
                  {processingId === searchResult.id ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : searchResult.isActive ? (
                    <ShieldAlert className="w-3.5 h-3.5" />
                  ) : (
                    <UserCheck className="w-3.5 h-3.5" />
                  )}
                  {searchResult.isActive ? "Khóa tài khoản" : "Mở khóa"}
                </button>
              )}

              {/* Assign role */}
              {searchResult.role !== "Admin" && (
                <button
                  disabled={processingId === searchResult.id}
                  onClick={() => handleAssignRole(searchResult, "PlatformAdmin")}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold bg-red-500/10 text-red-400 hover:bg-red-500/20 border border-red-500/20 transition-colors disabled:opacity-50"
                >
                  Gán quyền Admin
                </button>
              )}
              {searchResult.role === "Admin" && (
                <button
                  disabled={processingId === searchResult.id}
                  onClick={() => handleAssignRole(searchResult, "Customer")}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold bg-blue-500/10 text-blue-400 hover:bg-blue-500/20 border border-blue-500/20 transition-colors disabled:opacity-50"
                >
                  Hạ về Customer
                </button>
              )}
            </div>
          </div>
        )}
      </div>

      {/* Tạo tài khoản nhân viên (UC22 luồng 4D, FR65) */}
      <form
        onSubmit={handleCreate}
        noValidate
        className="bg-[#141A1E] border border-slate-800 rounded-2xl p-6 space-y-4"
      >
        <div>
          <h2 className="text-sm font-bold text-white flex items-center gap-2">
            <UserPlus className="w-4 h-4 text-emerald-400" /> Tạo tài khoản nhân viên
          </h2>
          <p className="text-xs text-slate-400 mt-1">
            Hệ thống sinh mật khẩu tạm; người dùng phải đổi mật khẩu ở lần đăng nhập đầu tiên.
          </p>
        </div>
        <div className="grid sm:grid-cols-2 gap-3">
          <div>
            <label htmlFor="staff-full-name" className="text-xs text-slate-400 block mb-1">
              Họ tên <span className="text-red-400">*</span>
            </label>
            <input
              id="staff-full-name"
              value={newFullName}
              maxLength={150}
              autoComplete="name"
              aria-invalid={Boolean(createFieldErrors.fullName)}
              onChange={(e) => handleStaffChange("fullName", e.target.value, setNewFullName)}
              onBlur={(e) => handleStaffBlur("fullName", e.target.value)}
              placeholder="Nguyễn Văn A"
              className={`w-full bg-slate-900 border rounded-xl px-3.5 py-2 text-xs text-white placeholder:text-slate-500 focus:outline-none transition-colors ${
                createFieldErrors.fullName
                  ? "border-red-500 focus:border-red-500"
                  : "border-slate-700 focus:border-emerald-500"
              }`}
            />
            {createFieldErrors.fullName && (
              <p role="alert" className="text-xs text-red-400 mt-1">{createFieldErrors.fullName}</p>
            )}
          </div>
          <div>
            <label htmlFor="staff-new-email" className="text-xs text-slate-400 block mb-1">
              Email <span className="text-red-400">*</span>
            </label>
            <input
              id="staff-new-email"
              type="email"
              value={newEmail}
              maxLength={256}
              autoComplete="email"
              aria-invalid={Boolean(createFieldErrors.email)}
              onChange={(e) => handleStaffChange("email", e.target.value, setNewEmail)}
              onBlur={(e) => handleStaffBlur("email", e.target.value)}
              placeholder="name@example.com"
              className={`w-full bg-slate-900 border rounded-xl px-3.5 py-2 text-xs text-white placeholder:text-slate-500 focus:outline-none transition-colors ${
                createFieldErrors.email
                  ? "border-red-500 focus:border-red-500"
                  : "border-slate-700 focus:border-emerald-500"
              }`}
            />
            {createFieldErrors.email && (
              <p role="alert" className="text-xs text-red-400 mt-1">{createFieldErrors.email}</p>
            )}
          </div>
          <div>
            <label htmlFor="staff-phone" className="text-xs text-slate-400 block mb-1">
              Số điện thoại <span className="text-red-400">*</span>
            </label>
            <input
              id="staff-phone"
              type="tel"
              inputMode="numeric"
              value={newPhone}
              maxLength={11}
              autoComplete="tel"
              aria-invalid={Boolean(createFieldErrors.phone)}
              onChange={(e) => handleStaffChange("phone", e.target.value, setNewPhone)}
              onBlur={(e) => handleStaffBlur("phone", e.target.value)}
              placeholder="0912345678"
              className={`w-full bg-slate-900 border rounded-xl px-3.5 py-2 text-xs text-white placeholder:text-slate-500 focus:outline-none transition-colors ${
                createFieldErrors.phone
                  ? "border-red-500 focus:border-red-500"
                  : "border-slate-700 focus:border-emerald-500"
              }`}
            />
            {createFieldErrors.phone && (
              <p role="alert" className="text-xs text-red-400 mt-1">{createFieldErrors.phone}</p>
            )}
          </div>
          <div>
            <label htmlFor="staff-role" className="text-xs text-slate-400 block mb-1">Vai trò</label>
            <select
              id="staff-role"
              value={newRole}
              onChange={(e) => setNewRole(e.target.value as StaffAccountRole)}
              className="w-full bg-slate-900 border border-slate-700 rounded-xl px-3.5 py-2 text-xs text-white focus:outline-none focus:border-emerald-500"
            >
              <option value="CheckInStaff">Nhân viên check-in</option>
              <option value="PlatformAdmin">Admin</option>
            </select>
          </div>
        </div>
        {createError && (
          <p role="alert" className="text-xs text-red-400 whitespace-pre-line">{createError}</p>
        )}
        <button
          type="submit"
          disabled={creating}
          className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold disabled:opacity-50"
        >
          {creating && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
          Tạo tài khoản
        </button>

        {created && (
          <div role="status" className="bg-amber-500/10 border border-amber-500/30 rounded-xl p-4 space-y-2">
            <p className="text-xs text-slate-200">
              Đã tạo tài khoản <span className="font-semibold">{created.user.email}</span> (
              {ROLE_LABELS[created.user.role]}).
            </p>
            <p className="text-xs text-amber-300 flex items-center gap-1.5">
              <KeyRound className="w-3.5 h-3.5" /> Mật khẩu tạm chỉ hiện một lần. Hãy gửi cho người dùng ngay.
            </p>
            <div className="flex items-center gap-2">
              <code className="flex-1 bg-slate-950 border border-slate-700 rounded-lg px-3 py-2 text-sm text-white font-mono select-all">
                {created.temporaryPassword}
              </code>
              <button
                type="button"
                onClick={() => void handleCopy()}
                className="inline-flex items-center gap-1.5 px-3 py-2 rounded-lg text-xs font-semibold bg-slate-800 text-slate-200 hover:bg-slate-700"
              >
                <Copy className="w-3.5 h-3.5" /> {copied ? "Đã sao chép" : "Sao chép"}
              </button>
            </div>
            <button
              type="button"
              onClick={() => setCreated(null)}
              className="text-xs text-slate-400 hover:text-white"
            >
              Đã ghi lại, ẩn mật khẩu
            </button>
          </div>
        )}
      </form>

      {/* Info note */}
      <div className="bg-slate-800/40 border border-slate-700/50 rounded-xl p-4 text-xs text-slate-400 space-y-1">
        <p className="font-semibold text-slate-300">Lưu ý về phân quyền:</p>
        <ul className="list-disc list-inside space-y-0.5 ml-1">
          <li>
            <span className="text-blue-400 font-semibold">Khách hàng</span>: Người
            dùng mặc định — mua vé; đăng ký làm Ban tổ chức và chờ Admin duyệt.
          </li>
          <li>
            <span className="text-amber-400 font-semibold">Nhân viên check-in</span>: Do
            Admin tạo; Ban tổ chức phân công theo sự kiện để quét vé.
          </li>
          <li>
            <span className="text-red-400 font-semibold">Admin</span>: Quản trị
            viên hệ thống — duyệt sự kiện và quản lý tài khoản.
          </li>
          <li>
            Không thể khóa hoặc hạ quyền Admin cuối cùng trong hệ thống.
          </li>
        </ul>
      </div>
    </div>
  );
};