import { Link, Outlet, useNavigate } from "react-router-dom";
import { LogOut, ScanLine } from "lucide-react";
import { useAuthStore } from "../../stores/useAuthStore";

/** Khung gọn cho Nhân viên check-in: không kèm thanh điều hướng của Ban tổ chức. */
export const StaffLayout = () => {
  const navigate = useNavigate();
  const { user, logout } = useAuthStore();

  return (
    <div className="min-h-screen bg-[#090D10] text-slate-100">
      <header className="h-14 border-b border-slate-800 bg-[#0D1217] px-4 flex items-center justify-between">
        <Link to="/staff/check-in" className="flex items-center gap-2 text-sm font-semibold text-white">
          <span className="w-7 h-7 rounded-lg bg-emerald-500/20 text-emerald-400 flex items-center justify-center">
            <ScanLine className="w-4 h-4" />
          </span>
          EventGO · Soát vé
        </Link>
        <div className="flex items-center gap-3 text-xs">
          <span className="hidden sm:inline text-slate-400 truncate max-w-[180px]">{user?.fullName}</span>
          <button
            type="button"
            onClick={() => {
              logout();
              navigate("/login", { replace: true });
            }}
            className="inline-flex items-center gap-1.5 text-slate-400 hover:text-white"
          >
            <LogOut className="w-4 h-4" /> Đăng xuất
          </button>
        </div>
      </header>
      <main className="p-4 sm:p-6">
        <Outlet />
      </main>
    </div>
  );
};
