import { useState, useEffect } from "react";
import { Link } from "react-router-dom";
import {
  Shield,
  Users,
  CalendarCheck,
  TrendingUp,
  DollarSign,
  Loader2,
  AlertCircle,
  ArrowRight,
} from "lucide-react";
import {
  getPendingEventCount,
  getEventsForReview,
} from "../../services/adminService";
import type { ManagedEventResponse } from "../../types";

function formatShortDate(dateStr: string): string {
  const d = new Date(dateStr);
  const day = d.getDate().toString().padStart(2, "0");
  const month = (d.getMonth() + 1).toString().padStart(2, "0");
  const year = d.getFullYear();
  return `${day}.${month}.${year}`;
}

export const AdminDashboardPage = () => {
  const [pendingCount, setPendingCount] = useState<number | null>(null);
  const [pendingEvents, setPendingEvents] = useState<ManagedEventResponse[]>(
    [],
  );
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);

    Promise.all([
      getPendingEventCount(),
      getEventsForReview("PendingApproval"),
    ])
      .then(([countRes, eventsRes]) => {
        if (cancelled) return;
        setPendingCount(countRes.count);
        const latest = [...eventsRes].sort(
          (a, b) =>
            new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime(),
        );
        setPendingEvents(latest.slice(0, 5));
      })
      .catch((err: unknown) => {
        if (cancelled) return;
        setError(
          (err as { message?: string })?.message ??
            "Không thể tải dữ liệu sự kiện chờ duyệt.",
        );
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });

    return () => {
      cancelled = true;
    };
  }, []);

  const pendingStatValue = loading
    ? null
    : pendingCount !== null
      ? `${pendingCount} sự kiện`
      : "—";

  const pendingStatChange = loading
    ? "Đang cập nhật…"
    : pendingCount === 0
      ? "Không có sự kiện chờ"
      : "Cần xử lý";

  const systemStats = [
    {
      label: "Tổng giao dịch toàn sàn",
      value: "1.890.000.000đ",
      change: "+24.5%",
      icon: DollarSign,
    },
    {
      label: "Tổng số User",
      value: "24.510",
      change: "+1.200 tháng này",
      icon: Users,
    },
    {
      label: "Sự kiện chờ phê duyệt",
      value: pendingStatValue,
      change: pendingStatChange,
      icon: CalendarCheck,
      to: "/admin/events",
    },
    {
      label: "Tỷ lệ check-in thành công",
      value: "99.4%",
      change: "+0.2%",
      icon: TrendingUp,
    },
  ];

  return (
    <div className="space-y-8">
      <div>
        <h1 className="text-2xl font-bold text-white flex items-center gap-2">
          <Shield className="w-6 h-6 text-red-400" />
          Bảng điều khiển Quản trị viên (Admin)
        </h1>
        <p className="text-xs text-slate-400 mt-1">
          Giám sát hoạt động toàn sàn, kiểm duyệt sự kiện và bảo đảm an toàn hệ
          thống
        </p>
      </div>

      {/* Stats */}
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        {systemStats.map((item) => {
          const Icon = item.icon;
          const cardContent = (
            <div className="p-5 rounded-2xl bg-[#0D1217] border border-slate-800 space-y-3 hover:border-slate-700 transition-colors h-full">
              <div className="flex justify-between items-center text-slate-400">
                <span className="text-xs">{item.label}</span>
                <div className="w-7 h-7 rounded-lg bg-red-500/10 text-red-400 flex items-center justify-center">
                  <Icon className="w-4 h-4" />
                </div>
              </div>
              <div className="text-xl font-bold text-white">
                {item.value === null ? (
                  <Loader2 className="w-4 h-4 animate-spin text-red-400" />
                ) : (
                  item.value
                )}
              </div>
              <div className="text-[11px] text-slate-400 flex items-center justify-between">
                <span>{item.change}</span>
                {item.to && (
                  <span className="text-red-400 inline-flex items-center gap-1 font-medium">
                    Kiểm duyệt <ArrowRight className="w-3 h-3" />
                  </span>
                )}
              </div>
            </div>
          );

          return item.to ? (
            <Link key={item.label} to={item.to} className="block">
              {cardContent}
            </Link>
          ) : (
            <div key={item.label}>{cardContent}</div>
          );
        })}
      </div>

      {/* Quick logs & health */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
        <div className="bg-[#0D1217] border border-slate-800 rounded-2xl p-6 space-y-4">
          <div className="flex items-center justify-between gap-2">
            <h2 className="text-sm font-bold text-white">
              Yêu cầu kiểm duyệt mới nhất
            </h2>
            <Link
              to="/admin/events"
              className="inline-flex items-center gap-1 text-xs text-red-400 hover:underline font-medium"
            >
              <span>Xem tất cả</span>
              <ArrowRight className="w-3.5 h-3.5" />
            </Link>
          </div>

          {loading ? (
            <div className="flex items-center justify-center py-8 gap-3 text-slate-400">
              <Loader2 className="w-5 h-5 animate-spin text-red-400" />
              <span className="text-xs">Đang tải danh sách chờ duyệt…</span>
            </div>
          ) : error ? (
            <div className="flex items-center gap-2 p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-xs text-red-400">
              <AlertCircle className="w-4 h-4 shrink-0" />
              <span>{error}</span>
            </div>
          ) : pendingEvents.length === 0 ? (
            <div className="py-8 text-center text-xs text-slate-500">
              Hiện không có sự kiện nào đang chờ phê duyệt.
            </div>
          ) : (
            <div className="space-y-3 text-xs">
              {pendingEvents.map((ev) => (
                <Link
                  key={ev.id}
                  to="/admin/events"
                  className="p-3 rounded-xl bg-slate-900 border border-slate-800 hover:border-slate-700 transition-colors flex justify-between items-center gap-3"
                >
                  <div className="min-w-0">
                    <p className="font-semibold text-white truncate">
                      {ev.title}
                    </p>
                    <p className="text-slate-400 text-[11px] truncate">
                      BTC: {ev.organizationName} · Ngày diễn ra:{" "}
                      {formatShortDate(ev.startsAt)}
                    </p>
                  </div>
                  <span className="shrink-0 px-2.5 py-1 rounded-full bg-amber-500/10 text-amber-400 border border-amber-500/20 font-medium">
                    Chờ duyệt
                  </span>
                </Link>
              ))}
            </div>
          )}
        </div>

        <div className="bg-[#0D1217] border border-slate-800 rounded-2xl p-6 space-y-4">
          <h2 className="text-sm font-bold text-white">Trạng thái hệ thống</h2>
          <div className="space-y-3 text-xs text-slate-300">
            <div className="flex justify-between items-center py-2 border-b border-slate-800/80">
              <span className="text-slate-400">Database (SQL Server):</span>
              <span className="text-emerald-400 font-semibold">
                Kết nối tốt (1433)
              </span>
            </div>
            <div className="flex justify-between items-center py-2 border-b border-slate-800/80">
              <span className="text-slate-400">Backend API:</span>
              <span className="text-emerald-400 font-semibold">
                Đang hoạt động (5248)
              </span>
            </div>
            <div className="flex justify-between items-center py-2">
              <span className="text-slate-400">Cổng thanh toán:</span>
              <span className="text-emerald-400 font-semibold">
                VNPAY, MoMo sẵn sàng
              </span>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
};