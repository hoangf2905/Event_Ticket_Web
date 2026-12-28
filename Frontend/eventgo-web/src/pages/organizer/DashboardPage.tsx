import { useCallback, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import {
  Plus,
  Users,
  Ticket,
  DollarSign,
  Calendar,
  Loader2,
  AlertCircle,
  RefreshCw,
} from "lucide-react";
import { getMyEvents } from "../../services/eventService";
import { getOrganizerDashboardStats } from "../../services/adminService";
import type {
  ManagedEventResponse,
  OrganizerDashboardStatsResponse,
} from "../../types";

function formatEventDate(startsAt: string): string {
  const d = new Date(startsAt);
  const day = d.getDate().toString().padStart(2, "0");
  const month = (d.getMonth() + 1).toString().padStart(2, "0");
  const year = d.getFullYear();
  return `${day}.${month}.${year}`;
}

function getStatusLabel(status: string): string {
  const map: Record<string, string> = {
    Draft: "Bản nháp",
    PendingApproval: "Chờ duyệt",
    Approved: "Đã duyệt",
    Published: "Đang bán",
    Paused: "Tạm dừng",
    Hidden: "Bị ẩn bởi Admin",
    Rejected: "Bị từ chối",
    Cancelled: "Đã hủy",
    Completed: "Đã kết thúc",
  };
  return map[status] ?? status;
}

function getStatusClass(status: string): string {
  if (status === "Published")
    return "bg-emerald-500/10 text-emerald-400 border border-emerald-500/20";
  if (status === "Approved")
    return "bg-blue-500/10 text-blue-400 border border-blue-500/20";
  if (status === "PendingApproval")
    return "bg-amber-500/10 text-amber-400 border border-amber-500/20";
  if (status === "Paused")
    return "bg-sky-500/10 text-sky-400 border border-sky-500/20";
  if (status === "Hidden")
    return "bg-fuchsia-500/10 text-fuchsia-400 border border-fuchsia-500/20";
  if (status === "Rejected")
    return "bg-red-500/10 text-red-400 border border-red-500/20";
  return "bg-slate-800 text-slate-400";
}

export const OrganizerDashboardPage = () => {
  const [events, setEvents] = useState<ManagedEventResponse[]>([]);
  const [statsData, setStatsData] = useState<OrganizerDashboardStatsResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadDashboard = useCallback(async () => {
    setLoading(true);
    setError(null);
    const [eventsRes, statsRes] = await Promise.allSettled([
      getMyEvents(),
      getOrganizerDashboardStats(),
    ]);

    if (eventsRes.status === "fulfilled") {
      setEvents(eventsRes.value);
    } else {
      setError(
        (eventsRes.reason as { message?: string })?.message ??
          "Không thể tải danh sách sự kiện.",
      );
    }

    if (statsRes.status === "fulfilled") {
      setStatsData(statsRes.value);
    } else if (eventsRes.status === "fulfilled") {
      setError(
        (statsRes.reason as { message?: string })?.message ??
          "Không thể tải số liệu thống kê.",
      );
    }

    setLoading(false);
  }, []);

  useEffect(() => {
    void loadDashboard();
  }, [loadDashboard]);

  const stats = [
    {
      label: "Sự kiện đang mở",
      value: statsData ? `${statsData.publishedEventsCount} sự kiện` : "—",
      change: "Đang mở bán",
      icon: Calendar,
    },
    {
      label: "Vé đã bán",
      value: statsData ? `${statsData.soldTicketsCount.toLocaleString("vi-VN")} vé` : "—",
      change: statsData
        ? `${statsData.checkedInTicketsCount.toLocaleString("vi-VN")} vé đã check-in`
        : "Chưa có dữ liệu",
      icon: Ticket,
    },
    {
      label: "Tổng sự kiện",
      value: statsData ? `${statsData.totalEventsCount} sự kiện` : "—",
      change: "Bao gồm bản nháp",
      icon: Users,
    },
    {
      label: "Doanh thu thực tế",
      value: statsData ? `${statsData.totalRevenue.toLocaleString("vi-VN")}đ` : "—",
      change: statsData
        ? `${statsData.paidOrdersCount.toLocaleString("vi-VN")} đơn đã thanh toán`
        : "Chưa có dữ liệu",
      icon: DollarSign,
    },
  ];

  return (
    <div className="space-y-8">
      {/* Header */}
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-bold text-white tracking-tight">
            Kênh Ban Tổ Chức
          </h1>
          <p className="text-sm text-slate-400 mt-1">
            Tổng quan hiệu suất bán vé và quản lý các sự kiện của bạn
          </p>
        </div>
        <div className="flex flex-wrap gap-3">
          <button
            type="button"
            onClick={() => void loadDashboard()}
            disabled={loading}
            className="inline-flex items-center gap-1.5 px-3 py-2 rounded-xl bg-slate-800 hover:bg-slate-700 text-slate-200 text-xs font-medium transition-colors disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? "animate-spin" : ""}`} />
            <span>Làm mới</span>
          </button>
          <Link
            to="/organizer/events"
            className="inline-flex items-center gap-2 px-4 py-2 rounded-xl border border-emerald-500/30 bg-emerald-500/10 text-emerald-400 hover:bg-emerald-500/20 text-xs font-semibold transition-colors"
          >
            <span>Phân công nhân viên check-in</span>
          </Link>
          <Link
            to="/organizer/create-event"
            className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors"
          >
            <Plus className="w-4 h-4" />
            <span>Tạo sự kiện mới</span>
          </Link>
        </div>
      </div>

      {error && (
        <div role="alert" className="flex items-center gap-2 p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-xs text-red-400">
          <AlertCircle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      {/* Stats Cards */}
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        {stats.map((s) => {
          const Icon = s.icon;
          return (
            <div
              key={s.label}
              className="p-5 rounded-2xl bg-[#141A1E] border border-slate-800 space-y-3"
            >
              <div className="flex justify-between items-center text-slate-400">
                <span className="text-xs">{s.label}</span>
                <div className="w-7 h-7 rounded-lg bg-emerald-500/10 text-emerald-400 flex items-center justify-center">
                  <Icon className="w-4 h-4" />
                </div>
              </div>
              <div className="text-xl font-bold text-white tabular-nums">
                {loading ? (
                  <Loader2 className="w-4 h-4 animate-spin text-emerald-400" />
                ) : (
                  s.value
                )}
              </div>
              <div className="text-[11px] text-emerald-400 font-medium">
                {s.change}
              </div>
            </div>
          );
        })}
      </div>

      {/* Events quick table */}
      <div className="bg-[#141A1E] border border-slate-800 rounded-2xl p-6 space-y-4">
        <div className="flex justify-between items-center">
          <h2 className="text-base font-bold text-white">Sự kiện gần đây</h2>
          <Link
            to="/organizer/events"
            className="text-xs text-emerald-400 hover:underline"
          >
            Xem tất cả
          </Link>
        </div>

        {loading ? (
          <div className="flex items-center justify-center py-8 gap-3 text-slate-400">
            <Loader2 className="w-5 h-5 animate-spin text-emerald-400" />
            <span className="text-sm">Đang tải…</span>
          </div>
        ) : events.length === 0 ? (
          <p className="text-xs text-slate-500 text-center py-8">
            Bạn chưa tạo sự kiện nào.
          </p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead>
                <tr className="border-b border-slate-800 text-slate-400">
                  <th className="pb-3 font-semibold">Tên sự kiện</th>
                  <th className="pb-3 font-semibold">Ngày diễn ra</th>
                  <th className="pb-3 font-semibold">Tổ chức</th>
                  <th className="pb-3 font-semibold">Trạng thái</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-800/60 text-slate-300">
                {events.slice(0, 5).map((ev) => (
                  <tr key={ev.id}>
                    <td className="py-3 font-semibold text-white">{ev.title}</td>
                    <td className="py-3">{formatEventDate(ev.startsAt)}</td>
                    <td className="py-3 text-slate-400">{ev.organizationName}</td>
                    <td className="py-3">
                      <span
                        className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${getStatusClass(ev.status)}`}
                      >
                        {getStatusLabel(ev.status)}
                      </span>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
};
