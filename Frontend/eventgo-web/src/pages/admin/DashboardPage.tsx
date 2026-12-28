import { useCallback, useEffect, useState } from "react";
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
  RefreshCw,
} from "lucide-react";
import {
  getAdminDashboardStats,
  getEventsForReview,
  getHealthStatus,
} from "../../services/adminService";
import type {
  AdminDashboardStatsResponse,
  HealthCheckResponse,
  ManagedEventResponse,
} from "../../types";

function formatShortDate(dateStr: string): string {
  const d = new Date(dateStr);
  const day = d.getDate().toString().padStart(2, "0");
  const month = (d.getMonth() + 1).toString().padStart(2, "0");
  const year = d.getFullYear();
  return `${day}.${month}.${year}`;
}

function formatVnd(amount: number): string {
  return `${amount.toLocaleString("vi-VN")}đ`;
}

export const AdminDashboardPage = () => {
  const [stats, setStats] = useState<AdminDashboardStatsResponse | null>(null);
  const [health, setHealth] = useState<HealthCheckResponse | null>(null);
  const [healthFailed, setHealthFailed] = useState(false);
  const [pendingEvents, setPendingEvents] = useState<ManagedEventResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadDashboard = useCallback(async () => {
    setLoading(true);
    setError(null);
    setHealthFailed(false);

    const [statsResult, eventsResult, healthResult] = await Promise.allSettled([
      getAdminDashboardStats(),
      getEventsForReview("PendingApproval"),
      getHealthStatus(),
    ]);

    if (statsResult.status === "fulfilled") {
      setStats(statsResult.value);
    } else {
      setError(
        (statsResult.reason as { message?: string })?.message ??
          "Không thể tải số liệu tổng quan từ cơ sở dữ liệu.",
      );
    }

    if (eventsResult.status === "fulfilled") {
      const latest = [...eventsResult.value].sort(
        (a, b) =>
          new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime(),
      );
      setPendingEvents(latest.slice(0, 5));
    } else if (statsResult.status === "fulfilled") {
      setError(
        (eventsResult.reason as { message?: string })?.message ??
          "Không thể tải dữ liệu sự kiện chờ duyệt.",
      );
    }

    if (healthResult.status === "fulfilled") {
      setHealth(healthResult.value);
    } else {
      setHealth(null);
      setHealthFailed(true);
    }

    setLoading(false);
  }, []);

  useEffect(() => {
    void loadDashboard();
  }, [loadDashboard]);

  const checkInRateValue =
    loading
      ? null
      : !stats
        ? "—"
        : stats.totalActiveTickets === 0
          ? "—"
          : `${((stats.checkedInTickets / stats.totalActiveTickets) * 100).toFixed(1)}%`;

  const checkInRateChange =
    loading
      ? "Đang cập nhật…"
      : !stats
        ? "Chưa có dữ liệu"
        : stats.totalActiveTickets === 0
          ? "Chưa có vé phát hành"
          : `${stats.checkedInTickets.toLocaleString("vi-VN")}/${stats.totalActiveTickets.toLocaleString("vi-VN")} vé đã soát`;

  const systemStats = [
    {
      label: "Tổng giao dịch đã thanh toán",
      value: loading ? null : stats ? formatVnd(stats.totalTransactionAmount) : "—",
      change: loading
        ? "Đang cập nhật…"
        : stats
          ? `${stats.paidOrdersCount.toLocaleString("vi-VN")} đơn · ${formatVnd(stats.transactionAmountThisMonth)} tháng này`
          : "Chưa có dữ liệu",
      icon: DollarSign,
      to: "/admin/transactions",
      actionLabel: "Xem đơn hàng",
    },
    {
      label: "Tổng số User",
      value: loading ? null : stats ? stats.totalUsers.toLocaleString("vi-VN") : "—",
      change: loading
        ? "Đang cập nhật…"
        : stats
          ? `${stats.activeUsers.toLocaleString("vi-VN")} hoạt động · +${stats.newUsersThisMonth.toLocaleString("vi-VN")} tháng này`
          : "Chưa có dữ liệu",
      icon: Users,
      to: "/admin/users",
      actionLabel: "Quản lý",
    },
    {
      label: "Sự kiện chờ phê duyệt",
      value: loading ? null : stats ? `${stats.pendingEventsCount} sự kiện` : "—",
      change: loading
        ? "Đang cập nhật…"
        : !stats
          ? "Chưa có dữ liệu"
          : stats.pendingEventsCount === 0
            ? `Không có sự kiện chờ · ${stats.publishedEventsCount} đang mở`
            : `${stats.publishedEventsCount} đang mở bán`,
      icon: CalendarCheck,
      to: "/admin/events",
      actionLabel: "Kiểm duyệt",
    },
    {
      label: "Tỷ lệ check-in",
      value: checkInRateValue,
      change:
        !loading && stats && stats.checkInAnomalyCount > 0
          ? `${checkInRateChange} · ${stats.checkInAnomalyCount} cảnh báo`
          : checkInRateChange,
      icon: TrendingUp,
    },
  ];

  const dbStatusText = loading
    ? "Đang kiểm tra…"
    : health?.checks?.database === "Healthy"
      ? "Kết nối tốt"
      : healthFailed || health?.checks?.database
        ? "Mất kết nối"
        : "Không rõ";

  const dbStatusClass =
    loading
      ? "text-slate-400"
      : health?.checks?.database === "Healthy"
        ? "text-emerald-400"
        : "text-red-400";

  const apiStatusText = loading
    ? "Đang kiểm tra…"
    : health?.status === "Healthy"
      ? "Đang hoạt động"
      : healthFailed
        ? "Không phản hồi"
        : health?.status ?? "Không rõ";

  const apiStatusClass =
    loading
      ? "text-slate-400"
      : health?.status === "Healthy"
        ? "text-emerald-400"
        : "text-red-400";

  return (
    <div className="space-y-8">
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-bold text-white flex items-center gap-2">
            <Shield className="w-6 h-6 text-red-400" />
            Bảng điều khiển Quản trị viên (Admin)
          </h1>
          <p className="text-xs text-slate-400 mt-1">
            Số liệu thời gian thực từ cơ sở dữ liệu toàn hệ thống
          </p>
        </div>
        <button
          type="button"
          onClick={() => void loadDashboard()}
          disabled={loading}
          className="self-start sm:self-auto inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-medium bg-slate-800 hover:bg-slate-700 text-slate-200 transition-colors disabled:opacity-50"
        >
          <RefreshCw className={`w-3.5 h-3.5 ${loading ? "animate-spin" : ""}`} />
          Làm mới
        </button>
      </div>

      {error && (
        <div role="alert" className="flex items-center gap-2 p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-xs text-red-400">
          <AlertCircle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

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
              <div className="text-xl font-bold text-white tabular-nums">
                {item.value === null ? (
                  <Loader2 className="w-4 h-4 animate-spin text-red-400" />
                ) : (
                  item.value
                )}
              </div>
              <div className="text-[11px] text-slate-400 flex items-center justify-between gap-2">
                <span className="truncate">{item.change}</span>
                {item.to && (
                  <span className="text-red-400 inline-flex items-center gap-1 font-medium shrink-0">
                    {item.actionLabel} <ArrowRight className="w-3 h-3" />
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
              <span className={`font-semibold ${dbStatusClass}`}>
                {dbStatusText}
              </span>
            </div>
            <div className="flex justify-between items-center py-2 border-b border-slate-800/80">
              <span className="text-slate-400">Backend API:</span>
              <span className={`font-semibold ${apiStatusClass}`}>
                {apiStatusText}
              </span>
            </div>
            <div className="flex justify-between items-center py-2">
              <span className="text-slate-400">Cổng thanh toán (PaymentGate):</span>
              <span
                className={`font-semibold ${
                  loading
                    ? "text-slate-400"
                    : stats?.paymentGateConfigured
                      ? "text-emerald-400"
                      : "text-amber-400"
                }`}
              >
                {loading
                  ? "Đang kiểm tra…"
                  : stats?.paymentGateConfigured
                    ? "Đã cấu hình"
                    : "Chưa cấu hình"}
              </span>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
};
