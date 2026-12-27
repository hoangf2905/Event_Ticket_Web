import { useCallback, useEffect, useState, type FormEvent } from "react";
import {
  UserCheck,
  ShieldAlert,
  Search,
  Loader2,
  AlertCircle,
  Copy,
  KeyRound,
  UserPlus,
  Users,
  RefreshCw,
  ChevronLeft,
  ChevronRight,
  X,
} from "lucide-react";
import {
  getAdminUsers,
  updateAccountStatus,
  assignSystemRole,
  createStaffAccount,
} from "../../services/adminService";
import { useAuthStore } from "../../stores/useAuthStore";
import {
  emailSchema,
  PHONE_ERROR_MESSAGE,
  PHONE_REGEX,
} from "../../schemas/authSchemas";
import type {
  AdminUserResponse,
  CreateStaffAccountResponse,
  StaffAccountRole,
  UserRole,
} from "../../types";

const PAGE_SIZE = 10;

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

function formatDate(dateStr: string): string {
  const d = new Date(dateStr);
  return `${d.getDate().toString().padStart(2, "0")}.${(d.getMonth() + 1).toString().padStart(2, "0")}.${d.getFullYear()}`;
}

export const UserManagementPage = () => {
  const currentUser = useAuthStore((state) => state.user);

  // Danh sách toàn bộ người dùng từ database.
  const [users, setUsers] = useState<AdminUserResponse[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);
  const [searchInput, setSearchInput] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");
  const [roleFilter, setRoleFilter] = useState("");
  const [statusFilter, setStatusFilter] = useState<"" | "active" | "inactive">("");
  const [loadingList, setLoadingList] = useState(true);
  const [listError, setListError] = useState<string | null>(null);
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

  const loadUsers = useCallback(
    async (targetPage: number, search: string, role: string, status: "" | "active" | "inactive") => {
      setLoadingList(true);
      setListError(null);
      try {
        const res = await getAdminUsers({
          search: search || undefined,
          role: role || undefined,
          isActive: status === "" ? undefined : status === "active",
          page: targetPage,
          pageSize: PAGE_SIZE,
        });
        setUsers(res.items);
        setTotalCount(res.totalCount);
      } catch (err: unknown) {
        setListError(
          (err as { message?: string })?.message ?? "Không tải được danh sách người dùng.",
        );
      } finally {
        setLoadingList(false);
      }
    },
    [],
  );

  useEffect(() => {
    void loadUsers(page, appliedSearch, roleFilter, statusFilter);
  }, [page, appliedSearch, roleFilter, statusFilter, loadUsers]);

  const totalPages = Math.max(1, Math.ceil(totalCount / PAGE_SIZE));
  const rangeStart = totalCount === 0 ? 0 : (page - 1) * PAGE_SIZE + 1;
  const rangeEnd = Math.min(page * PAGE_SIZE, totalCount);

  const handleSearchSubmit = (e: FormEvent) => {
    e.preventDefault();
    setActionMessage(null);
    const trimmed = searchInput.trim();
    if (page !== 1) {
      setPage(1);
    }
    if (trimmed === appliedSearch && page === 1) {
      void loadUsers(1, trimmed, roleFilter, statusFilter);
    } else {
      setAppliedSearch(trimmed);
    }
  };

  const handleClearSearch = () => {
    setSearchInput("");
    setAppliedSearch("");
    setPage(1);
  };

  const replaceUserRow = (updated: AdminUserResponse) => {
    setUsers((prev) => prev.map((item) => (item.id === updated.id ? updated : item)));
  };

  const handleToggleStatus = async (user: AdminUserResponse) => {
    setProcessingId(user.id);
    setActionMessage(null);
    try {
      const updated = await updateAccountStatus(user.id, !user.isActive);
      replaceUserRow(updated);
      setActionMessage(
        updated.isActive
          ? `✓ Đã mở khóa tài khoản ${updated.email}.`
          : `✓ Đã khóa tài khoản ${updated.email}.`,
      );
      if (statusFilter !== "") {
        void loadUsers(page, appliedSearch, roleFilter, statusFilter);
      }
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
      replaceUserRow(updated);
      setActionMessage(
        `✓ Đã chuyển vai trò của ${updated.email} sang ${ROLE_LABELS[updated.role]}.`,
      );
      if (roleFilter !== "") {
        void loadUsers(page, appliedSearch, roleFilter, statusFilter);
      }
    } catch (err: unknown) {
      setActionMessage((err as { message?: string })?.message ?? "Thao tác thất bại.");
    } finally {
      setProcessingId(null);
    }
  };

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
      // Làm mới danh sách user để thấy tài khoản vừa tạo.
      if (page !== 1) {
        setPage(1);
      } else {
        void loadUsers(1, appliedSearch, roleFilter, statusFilter);
      }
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

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-bold text-white">Quản lý người dùng</h1>
        <p className="text-xs text-slate-400 mt-1">
          Xem toàn bộ tài khoản đã đăng ký, lọc tìm, thay đổi vai trò/trạng thái và tạo tài khoản nhân viên
        </p>
      </div>

      {/* Danh sách toàn bộ người dùng từ database */}
      <div className="bg-[#141A1E] border border-slate-800 rounded-2xl p-6 space-y-4">
        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
          <div className="flex items-center gap-2.5">
            <Users className="w-4 h-4 text-emerald-400" />
            <h2 className="text-sm font-bold text-white">Danh sách tài khoản</h2>
            <span className="px-2 py-0.5 rounded-full text-[11px] font-semibold bg-slate-800 text-slate-300 border border-slate-700">
              {totalCount} tài khoản
            </span>
          </div>
          <button
            type="button"
            onClick={() => void loadUsers(page, appliedSearch, roleFilter, statusFilter)}
            disabled={loadingList}
            className="self-start sm:self-auto inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-medium bg-slate-800 hover:bg-slate-700 text-slate-200 transition-colors disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loadingList ? "animate-spin" : ""}`} />
            Làm mới
          </button>
        </div>

        {/* Bộ lọc & tìm kiếm */}
        <form onSubmit={handleSearchSubmit} className="grid grid-cols-1 md:grid-cols-12 gap-2.5">
          <div className="relative md:col-span-6">
            <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
            <input
              type="text"
              value={searchInput}
              onChange={(e) => setSearchInput(e.target.value)}
              placeholder="Tìm theo họ tên, email hoặc số điện thoại..."
              className="w-full h-9 bg-slate-900 border border-slate-700 rounded-xl pl-9 pr-8 text-xs text-white placeholder:text-slate-500 focus:outline-none focus:border-emerald-500"
            />
            {searchInput && (
              <button
                type="button"
                onClick={handleClearSearch}
                aria-label="Xóa từ khóa tìm kiếm"
                className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-white"
              >
                <X className="w-3.5 h-3.5" />
              </button>
            )}
          </div>
          <select
            aria-label="Lọc theo vai trò"
            value={roleFilter}
            onChange={(e) => {
              setRoleFilter(e.target.value);
              setPage(1);
            }}
            className="md:col-span-2 h-9 bg-slate-900 border border-slate-700 rounded-xl px-3 text-xs text-white focus:outline-none focus:border-emerald-500"
          >
            <option value="">Tất cả vai trò</option>
            <option value="Customer">Khách hàng</option>
            <option value="Organizer">Ban tổ chức</option>
            <option value="CheckInStaff">Nhân viên check-in</option>
            <option value="PlatformAdmin">Admin</option>
          </select>
          <select
            aria-label="Lọc theo trạng thái"
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value as "" | "active" | "inactive");
              setPage(1);
            }}
            className="md:col-span-2 h-9 bg-slate-900 border border-slate-700 rounded-xl px-3 text-xs text-white focus:outline-none focus:border-emerald-500"
          >
            <option value="">Tất cả trạng thái</option>
            <option value="active">Hoạt động</option>
            <option value="inactive">Bị khóa</option>
          </select>
          <button
            type="submit"
            disabled={loadingList}
            className="md:col-span-2 h-9 px-4 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors disabled:opacity-50 inline-flex items-center justify-center gap-1.5"
          >
            {loadingList && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
            Tìm kiếm
          </button>
        </form>

        {actionMessage && (
          <p
            role="status"
            className={`text-xs ${actionMessage.startsWith("✓") ? "text-emerald-400" : "text-red-400"}`}
          >
            {actionMessage}
          </p>
        )}

        {listError && (
          <div role="alert" className="flex items-center justify-between gap-3 p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-red-400 text-xs">
            <span className="flex items-center gap-2">
              <AlertCircle className="w-4 h-4 shrink-0" />
              {listError}
            </span>
            <button
              type="button"
              onClick={() => void loadUsers(page, appliedSearch, roleFilter, statusFilter)}
              className="px-2.5 py-1 rounded-lg bg-red-500/20 hover:bg-red-500/30 font-semibold shrink-0"
            >
              Thử lại
            </button>
          </div>
        )}

        <div className="overflow-x-auto rounded-xl border border-slate-800">
          <table className="w-full text-left border-collapse min-w-[780px]">
            <thead>
              <tr className="bg-slate-900/80 border-b border-slate-800 text-[11px] uppercase tracking-wider text-slate-400">
                <th className="py-3 px-4 font-semibold">Người dùng</th>
                <th className="py-3 px-4 font-semibold">Số điện thoại</th>
                <th className="py-3 px-4 font-semibold">Vai trò</th>
                <th className="py-3 px-4 font-semibold">Trạng thái</th>
                <th className="py-3 px-4 font-semibold">Ngày đăng ký</th>
                <th className="py-3 px-4 font-semibold text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-800/80 text-xs">
              {loadingList && users.length === 0 ? (
                <tr>
                  <td colSpan={6} className="py-10 text-center text-slate-400">
                    <span className="inline-flex items-center gap-2">
                      <Loader2 className="w-4 h-4 animate-spin text-emerald-400" />
                      Đang tải danh sách người dùng...
                    </span>
                  </td>
                </tr>
              ) : users.length === 0 ? (
                <tr>
                  <td colSpan={6} className="py-10 text-center text-slate-500">
                    Không tìm thấy tài khoản nào phù hợp.
                  </td>
                </tr>
              ) : (
                users.map((u) => {
                  const isSelf = currentUser?.id === u.id;
                  const isBusy = processingId === u.id;
                  return (
                    <tr key={u.id} className="hover:bg-slate-900/50 transition-colors">
                      <td className="py-3 px-4">
                        <p className="font-semibold text-white">
                          {u.fullName}
                          {isSelf && (
                            <span className="ml-1.5 text-[10px] font-medium text-emerald-400">
                              (Bạn)
                            </span>
                          )}
                        </p>
                        <p className="text-slate-400 mt-0.5">{u.email}</p>
                        {u.mustChangePassword && (
                          <p className="text-[10px] text-amber-400 mt-0.5">
                            Chưa đổi mật khẩu tạm
                          </p>
                        )}
                      </td>
                      <td className="py-3 px-4 text-slate-300 tabular-nums">
                        {u.phoneNumber || "—"}
                      </td>
                      <td className="py-3 px-4">
                        <span
                          className={`inline-flex px-2.5 py-0.5 rounded-full text-[10px] font-bold whitespace-nowrap ${ROLE_BADGE[u.role]}`}
                        >
                          {ROLE_LABELS[u.role]}
                        </span>
                      </td>
                      <td className="py-3 px-4">
                        <div className="flex flex-col gap-0.5">
                          <span
                            className={`font-semibold ${
                              u.isActive ? "text-emerald-400" : "text-red-400"
                            }`}
                          >
                            {u.isActive ? "Hoạt động" : "Bị khóa"}
                          </span>
                          {u.emailConfirmed !== undefined && (
                            <span
                              className={`text-[10px] ${
                                u.emailConfirmed ? "text-slate-500" : "text-amber-400"
                              }`}
                            >
                              {u.emailConfirmed ? "Email đã xác nhận" : "Chưa xác nhận email"}
                            </span>
                          )}
                        </div>
                      </td>
                      <td className="py-3 px-4 text-slate-400 tabular-nums whitespace-nowrap">
                        {u.createdAt ? formatDate(u.createdAt) : "—"}
                      </td>
                      <td className="py-3 px-4 text-right">
                        {isSelf ? (
                          <span className="text-[11px] text-slate-500">Tài khoản hiện tại</span>
                        ) : (
                          <div className="inline-flex flex-wrap justify-end gap-1.5">
                            {u.role !== "Admin" && (
                              <button
                                type="button"
                                disabled={isBusy}
                                onClick={() => void handleToggleStatus(u)}
                                className={`inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-[11px] font-semibold transition-colors disabled:opacity-50 ${
                                  u.isActive
                                    ? "bg-red-500/10 text-red-400 hover:bg-red-500/20 border border-red-500/20"
                                    : "bg-emerald-500/10 text-emerald-400 hover:bg-emerald-500/20 border border-emerald-500/20"
                                }`}
                              >
                                {isBusy ? (
                                  <Loader2 className="w-3 h-3 animate-spin" />
                                ) : u.isActive ? (
                                  <ShieldAlert className="w-3 h-3" />
                                ) : (
                                  <UserCheck className="w-3 h-3" />
                                )}
                                {u.isActive ? "Khóa" : "Mở khóa"}
                              </button>
                            )}
                            {u.role !== "Admin" ? (
                              <button
                                type="button"
                                disabled={isBusy}
                                onClick={() => void handleAssignRole(u, "PlatformAdmin")}
                                className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-[11px] font-semibold bg-red-500/10 text-red-400 hover:bg-red-500/20 border border-red-500/20 transition-colors disabled:opacity-50"
                              >
                                Gán Admin
                              </button>
                            ) : (
                              <button
                                type="button"
                                disabled={isBusy}
                                onClick={() => void handleAssignRole(u, "Customer")}
                                className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg text-[11px] font-semibold bg-blue-500/10 text-blue-400 hover:bg-blue-500/20 border border-blue-500/20 transition-colors disabled:opacity-50"
                              >
                                Hạ Customer
                              </button>
                            )}
                          </div>
                        )}
                      </td>
                    </tr>
                  );
                })
              )}
            </tbody>
          </table>
        </div>

        {/* Phân trang */}
        {totalCount > 0 && (
          <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2 text-xs text-slate-400">
            <span>
              Hiển thị <span className="text-slate-200 font-medium">{rangeStart}–{rangeEnd}</span>{" "}
              trên tổng số <span className="text-slate-200 font-medium">{totalCount}</span> tài khoản
            </span>
            <div className="flex items-center gap-2">
              <button
                type="button"
                disabled={page <= 1 || loadingList}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-200 disabled:opacity-40 transition-colors"
              >
                <ChevronLeft className="w-3.5 h-3.5" />
                Trước
              </button>
              <span className="px-2 tabular-nums">
                Trang <span className="text-white font-semibold">{page}</span> / {totalPages}
              </span>
              <button
                type="button"
                disabled={page >= totalPages || loadingList}
                onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-200 disabled:opacity-40 transition-colors"
              >
                Sau
                <ChevronRight className="w-3.5 h-3.5" />
              </button>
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
