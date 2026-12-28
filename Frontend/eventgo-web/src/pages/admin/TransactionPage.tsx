import { useCallback, useEffect, useState, type FormEvent } from "react";
import {
  AlertCircle,
  ChevronLeft,
  ChevronRight,
  Eye,
  Loader2,
  Receipt,
  RefreshCw,
  Search,
  Ticket,
  X,
} from "lucide-react";
import {
  getAdminOrderDetail,
  getAdminOrders,
} from "../../services/adminService";
import type {
  AdminOrderDetailResponse,
  AdminOrderSummaryResponse,
} from "../../types";

const PAGE_SIZE = 10;

const ORDER_STATUS_META: Record<string, { label: string; badge: string }> = {
  PendingPayment: {
    label: "Chờ thanh toán",
    badge: "bg-amber-500/10 text-amber-400 border border-amber-500/20",
  },
  Paid: {
    label: "Đã thanh toán",
    badge: "bg-emerald-500/10 text-emerald-400 border border-emerald-500/20",
  },
  Cancelled: {
    label: "Đã hủy",
    badge: "bg-slate-700/40 text-slate-300 border border-slate-600/40",
  },
  Expired: {
    label: "Hết hạn",
    badge: "bg-red-500/10 text-red-400 border border-red-500/20",
  },
  Refunded: {
    label: "Đã hoàn tiền",
    badge: "bg-sky-500/10 text-sky-400 border border-sky-500/20",
  },
};

const PAYMENT_STATUS_LABELS: Record<string, string> = {
  Pending: "Đang chờ",
  Succeeded: "Thành công",
  Failed: "Thất bại",
  Cancelled: "Đã hủy",
  Refunded: "Đã hoàn tiền",
};

const TICKET_STATUS_META: Record<string, { label: string; badge: string }> = {
  Valid: {
    label: "Hợp lệ",
    badge: "bg-emerald-500/10 text-emerald-400 border border-emerald-500/20",
  },
  Used: {
    label: "Đã check-in",
    badge: "bg-blue-500/10 text-blue-400 border border-blue-500/20",
  },
  Cancelled: {
    label: "Đã hủy",
    badge: "bg-red-500/10 text-red-400 border border-red-500/20",
  },
};

function formatDateTime(value: string | null | undefined): string {
  if (!value) return "—";
  return new Date(value).toLocaleString("vi-VN", {
    timeZone: "Asia/Ho_Chi_Minh",
    hour: "2-digit",
    minute: "2-digit",
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
  });
}

function formatMoney(amount: number, currency: string): string {
  if (!currency || currency.toUpperCase() === "VND") {
    return `${amount.toLocaleString("vi-VN")}đ`;
  }
  return `${amount.toLocaleString("vi-VN")} ${currency}`;
}

function orderStatusMeta(status: string) {
  return (
    ORDER_STATUS_META[status] ?? {
      label: status,
      badge: "bg-slate-800 text-slate-300 border border-slate-700",
    }
  );
}

export const TransactionPage = () => {
  const [orders, setOrders] = useState<AdminOrderSummaryResponse[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [page, setPage] = useState(1);

  const [orderCodeInput, setOrderCodeInput] = useState("");
  const [emailInput, setEmailInput] = useState("");
  const [eventTitleInput, setEventTitleInput] = useState("");
  const [statusFilter, setStatusFilter] = useState("");

  const [appliedFilters, setAppliedFilters] = useState({
    orderCode: "",
    email: "",
    eventTitle: "",
    status: "",
  });

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  // Modal chi tiết đơn hàng
  const [selectedOrderId, setSelectedOrderId] = useState<string | null>(null);
  const [detail, setDetail] = useState<AdminOrderDetailResponse | null>(null);
  const [loadingDetail, setLoadingDetail] = useState(false);
  const [detailError, setDetailError] = useState<string | null>(null);

  const loadOrders = useCallback(
    async (
      targetPage: number,
      filters: { orderCode: string; email: string; eventTitle: string; status: string },
    ) => {
      setLoading(true);
      setError(null);
      try {
        const res = await getAdminOrders({
          orderCode: filters.orderCode || undefined,
          email: filters.email || undefined,
          eventTitle: filters.eventTitle || undefined,
          status: filters.status || undefined,
          page: targetPage,
          pageSize: PAGE_SIZE,
        });
        setOrders(res.items);
        setTotalCount(res.totalCount);
      } catch (err: unknown) {
        setError(
          (err as { message?: string })?.message ??
            "Không thể tải danh sách giao dịch từ cơ sở dữ liệu.",
        );
      } finally {
        setLoading(false);
      }
    },
    [],
  );

  useEffect(() => {
    void loadOrders(page, appliedFilters);
  }, [page, appliedFilters, loadOrders]);

  const handleSearchSubmit = (e: FormEvent) => {
    e.preventDefault();
    const next = {
      orderCode: orderCodeInput.trim(),
      email: emailInput.trim(),
      eventTitle: eventTitleInput.trim(),
      status: statusFilter,
    };
    const same =
      next.orderCode === appliedFilters.orderCode &&
      next.email === appliedFilters.email &&
      next.eventTitle === appliedFilters.eventTitle &&
      next.status === appliedFilters.status;
    if (page !== 1) {
      setPage(1);
    }
    if (same && page === 1) {
      void loadOrders(1, next);
    } else {
      setAppliedFilters(next);
    }
  };

  const handleClearFilters = () => {
    setOrderCodeInput("");
    setEmailInput("");
    setEventTitleInput("");
    setStatusFilter("");
    setPage(1);
    setAppliedFilters({ orderCode: "", email: "", eventTitle: "", status: "" });
  };

  const openDetail = async (orderId: string) => {
    setSelectedOrderId(orderId);
    setDetail(null);
    setDetailError(null);
    setLoadingDetail(true);
    try {
      const data = await getAdminOrderDetail(orderId);
      setDetail(data);
    } catch (err: unknown) {
      setDetailError(
        (err as { message?: string })?.message ??
          "Không thể tải chi tiết đơn hàng.",
      );
    } finally {
      setLoadingDetail(false);
    }
  };

  const closeDetail = () => {
    setSelectedOrderId(null);
    setDetail(null);
    setDetailError(null);
  };

  const hasFilters = Boolean(
    appliedFilters.orderCode ||
      appliedFilters.email ||
      appliedFilters.eventTitle ||
      appliedFilters.status,
  );
  const totalPages = Math.max(1, Math.ceil(totalCount / PAGE_SIZE));
  const rangeStart = totalCount === 0 ? 0 : (page - 1) * PAGE_SIZE + 1;
  const rangeEnd = Math.min(page * PAGE_SIZE, totalCount);

  return (
    <div className="space-y-6">
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-bold text-white flex items-center gap-2">
            <Receipt className="w-6 h-6 text-emerald-400" />
            Giao dịch & Vé toàn sàn
          </h1>
          <p className="text-xs text-slate-400 mt-1">
            Lịch sử đơn hàng, giao dịch thanh toán, trạng thái xuất vé và đối soát tài chính từ cơ sở dữ liệu
          </p>
        </div>
        <div className="flex items-center gap-2.5 self-start sm:self-auto">
          <span className="px-2.5 py-1 rounded-full text-[11px] font-semibold bg-slate-800 text-slate-300 border border-slate-700">
            {totalCount.toLocaleString("vi-VN")} đơn hàng
          </span>
          <button
            type="button"
            onClick={() => void loadOrders(page, appliedFilters)}
            disabled={loading}
            className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-medium bg-slate-800 hover:bg-slate-700 text-slate-200 transition-colors disabled:opacity-50"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? "animate-spin" : ""}`} />
            Làm mới
          </button>
        </div>
      </div>

      {/* Bộ lọc */}
      <form
        onSubmit={handleSearchSubmit}
        className="bg-[#0D1217] border border-slate-800 rounded-2xl p-4 grid grid-cols-1 md:grid-cols-12 gap-2.5"
      >
        <div className="relative md:col-span-3">
          <Search className="w-3.5 h-3.5 text-slate-500 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
          <input
            type="text"
            value={orderCodeInput}
            onChange={(e) => setOrderCodeInput(e.target.value)}
            placeholder="Mã đơn hàng..."
            aria-label="Tìm theo mã đơn hàng"
            className="w-full h-9 bg-slate-900 border border-slate-700 rounded-xl pl-8 pr-3 text-xs text-white placeholder:text-slate-500 focus:outline-none focus:border-emerald-500"
          />
        </div>
        <input
          type="text"
          value={emailInput}
          onChange={(e) => setEmailInput(e.target.value)}
          placeholder="Email khách hàng..."
          aria-label="Tìm theo email khách hàng"
          className="md:col-span-3 h-9 bg-slate-900 border border-slate-700 rounded-xl px-3 text-xs text-white placeholder:text-slate-500 focus:outline-none focus:border-emerald-500"
        />
        <input
          type="text"
          value={eventTitleInput}
          onChange={(e) => setEventTitleInput(e.target.value)}
          placeholder="Tên sự kiện..."
          aria-label="Tìm theo tên sự kiện"
          className="md:col-span-2 h-9 bg-slate-900 border border-slate-700 rounded-xl px-3 text-xs text-white placeholder:text-slate-500 focus:outline-none focus:border-emerald-500"
        />
        <select
          aria-label="Lọc theo trạng thái đơn hàng"
          value={statusFilter}
          onChange={(e) => {
            const nextStatus = e.target.value;
            setStatusFilter(nextStatus);
            setPage(1);
            setAppliedFilters((prev) => ({ ...prev, status: nextStatus }));
          }}
          className="md:col-span-2 h-9 bg-slate-900 border border-slate-700 rounded-xl px-3 text-xs text-white focus:outline-none focus:border-emerald-500"
        >
          <option value="">Tất cả trạng thái</option>
          <option value="Paid">Đã thanh toán</option>
          <option value="PendingPayment">Chờ thanh toán</option>
          <option value="Expired">Hết hạn</option>
          <option value="Cancelled">Đã hủy</option>
          <option value="Refunded">Đã hoàn tiền</option>
        </select>
        <div className="md:col-span-2 flex gap-2">
          <button
            type="submit"
            disabled={loading}
            className="flex-1 h-9 px-3 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors disabled:opacity-50 inline-flex items-center justify-center gap-1.5"
          >
            {loading && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
            Tìm
          </button>
          {hasFilters && (
            <button
              type="button"
              onClick={handleClearFilters}
              title="Xóa bộ lọc"
              aria-label="Xóa bộ lọc"
              className="h-9 px-2.5 rounded-xl bg-slate-800 hover:bg-slate-700 text-slate-300 transition-colors"
            >
              <X className="w-3.5 h-3.5" />
            </button>
          )}
        </div>
      </form>

      {error && (
        <div role="alert" className="flex items-center justify-between gap-3 p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-xs text-red-400">
          <span className="flex items-center gap-2">
            <AlertCircle className="w-4 h-4 shrink-0" />
            {error}
          </span>
          <button
            type="button"
            onClick={() => void loadOrders(page, appliedFilters)}
            className="px-2.5 py-1 rounded-lg bg-red-500/20 hover:bg-red-500/30 font-semibold shrink-0"
          >
            Thử lại
          </button>
        </div>
      )}

      {/* Bảng giao dịch */}
      <div className="bg-[#0D1217] border border-slate-800 rounded-2xl overflow-hidden">
        <div className="overflow-x-auto">
          <table className="w-full text-left text-xs min-w-[920px]">
            <thead>
              <tr className="border-b border-slate-800 text-slate-400 bg-slate-900/60">
                <th className="py-3.5 px-4 font-semibold">Mã đơn</th>
                <th className="py-3.5 px-4 font-semibold">Khách hàng</th>
                <th className="py-3.5 px-4 font-semibold">Sự kiện</th>
                <th className="py-3.5 px-4 font-semibold text-center">Vé</th>
                <th className="py-3.5 px-4 font-semibold">Số tiền</th>
                <th className="py-3.5 px-4 font-semibold">Cổng TT</th>
                <th className="py-3.5 px-4 font-semibold">Thời gian</th>
                <th className="py-3.5 px-4 font-semibold">Trạng thái</th>
                <th className="py-3.5 px-4 font-semibold text-right">Chi tiết</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-800/60 text-slate-300">
              {loading && orders.length === 0 ? (
                <tr>
                  <td colSpan={9} className="py-12 text-center text-slate-400">
                    <span className="inline-flex items-center gap-2">
                      <Loader2 className="w-4 h-4 animate-spin text-emerald-400" />
                      Đang tải dữ liệu giao dịch...
                    </span>
                  </td>
                </tr>
              ) : orders.length === 0 ? (
                <tr>
                  <td colSpan={9} className="py-12 text-center text-slate-500">
                    {hasFilters
                      ? "Không có đơn hàng nào khớp với bộ lọc hiện tại."
                      : "Chưa có giao dịch nào trong hệ thống."}
                  </td>
                </tr>
              ) : (
                orders.map((order) => {
                  const statusMeta = orderStatusMeta(order.status);
                  const paymentStatusLabel = order.latestPaymentStatus
                    ? PAYMENT_STATUS_LABELS[order.latestPaymentStatus] ?? order.latestPaymentStatus
                    : null;
                  return (
                    <tr key={order.id} className="hover:bg-slate-800/30 transition-colors">
                      <td className="py-3.5 px-4 font-mono font-semibold text-white whitespace-nowrap">
                        {order.orderCode}
                      </td>
                      <td className="py-3.5 px-4">
                        <p className="font-medium text-white">{order.customerName}</p>
                        <p className="text-[11px] text-slate-400">{order.customerEmail}</p>
                      </td>
                      <td className="py-3.5 px-4 text-slate-300 max-w-[200px] truncate" title={order.eventTitle}>
                        {order.eventTitle || "—"}
                      </td>
                      <td className="py-3.5 px-4 text-center tabular-nums">
                        {order.ticketCount}
                      </td>
                      <td className="py-3.5 px-4 font-semibold text-emerald-400 tabular-nums whitespace-nowrap">
                        {formatMoney(order.totalAmount, order.currency)}
                      </td>
                      <td className="py-3.5 px-4">
                        <p className="text-slate-200">{order.latestPaymentProvider || "—"}</p>
                        {paymentStatusLabel && (
                          <p className="text-[10px] text-slate-500">{paymentStatusLabel}</p>
                        )}
                      </td>
                      <td className="py-3.5 px-4 text-slate-400 tabular-nums whitespace-nowrap">
                        {formatDateTime(order.paidAt ?? order.createdAt)}
                      </td>
                      <td className="py-3.5 px-4">
                        <span
                          className={`inline-flex px-2.5 py-0.5 rounded-full text-[10px] font-bold whitespace-nowrap ${statusMeta.badge}`}
                        >
                          {statusMeta.label}
                        </span>
                      </td>
                      <td className="py-3.5 px-4 text-right">
                        <button
                          type="button"
                          onClick={() => void openDetail(order.id)}
                          className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-200 text-[11px] font-semibold transition-colors"
                        >
                          <Eye className="w-3.5 h-3.5" />
                          Xem
                        </button>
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
          <div className="px-4 py-3 border-t border-slate-800 flex flex-col sm:flex-row sm:items-center justify-between gap-2 text-xs text-slate-400">
            <span>
              Hiển thị <span className="text-slate-200 font-medium">{rangeStart}–{rangeEnd}</span>{" "}
              trên tổng số <span className="text-slate-200 font-medium">{totalCount.toLocaleString("vi-VN")}</span> đơn hàng
            </span>
            <div className="flex items-center gap-2">
              <button
                type="button"
                disabled={page <= 1 || loading}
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
                disabled={page >= totalPages || loading}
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

      {/* Modal chi tiết đơn hàng */}
      {selectedOrderId && (
        <div
          className="fixed inset-0 z-50 bg-black/70 backdrop-blur-sm flex items-center justify-center p-4"
          onClick={closeDetail}
        >
          <div
            className="bg-[#0D1217] border border-slate-700 rounded-2xl max-w-3xl w-full max-h-[85vh] flex flex-col shadow-2xl"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="flex items-center justify-between px-6 py-4 border-b border-slate-800">
              <div className="min-w-0">
                <h2 className="text-base font-bold text-white truncate">
                  Chi tiết đơn hàng {detail ? detail.orderCode : ""}
                </h2>
                {detail && (
                  <p className="text-[11px] text-slate-400 mt-0.5">
                    Tạo lúc {formatDateTime(detail.createdAt)}
                    {detail.paidAt ? ` · Thanh toán lúc ${formatDateTime(detail.paidAt)}` : ""}
                  </p>
                )}
              </div>
              <button
                type="button"
                onClick={closeDetail}
                aria-label="Đóng chi tiết"
                className="p-1.5 rounded-lg text-slate-400 hover:text-white hover:bg-slate-800 transition-colors"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            <div className="p-6 overflow-y-auto space-y-5 text-xs">
              {loadingDetail ? (
                <div className="py-12 flex items-center justify-center gap-2 text-slate-400">
                  <Loader2 className="w-5 h-5 animate-spin text-emerald-400" />
                  <span>Đang tải chi tiết đơn hàng...</span>
                </div>
              ) : detailError ? (
                <div role="alert" className="flex items-center gap-2 p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-red-400">
                  <AlertCircle className="w-4 h-4 shrink-0" />
                  <span>{detailError}</span>
                </div>
              ) : detail ? (
                <>
                  {/* Khách hàng & Sự kiện */}
                  <div className="grid sm:grid-cols-2 gap-4">
                    <div className="p-4 rounded-xl bg-slate-900/60 border border-slate-800 space-y-1.5">
                      <p className="text-[11px] uppercase tracking-wider text-slate-400 font-semibold">
                        Khách hàng
                      </p>
                      <p className="text-sm font-bold text-white">{detail.customerName}</p>
                      <p className="text-slate-300">Email nhận vé: {detail.customerEmail}</p>
                      {detail.accountEmail && detail.accountEmail !== detail.customerEmail && (
                        <p className="text-slate-400">Tài khoản: {detail.accountEmail}</p>
                      )}
                      <p className="text-slate-300">SĐT: {detail.customerPhone || "—"}</p>
                    </div>
                    <div className="p-4 rounded-xl bg-slate-900/60 border border-slate-800 space-y-1.5">
                      <p className="text-[11px] uppercase tracking-wider text-slate-400 font-semibold">
                        Sự kiện & Tổng tiền
                      </p>
                      <p className="text-sm font-bold text-white">{detail.event.title}</p>
                      <p className="text-slate-400">
                        {detail.event.organizationName} · {detail.event.venueName}, {detail.event.city}
                      </p>
                      <div className="flex items-center justify-between pt-1">
                        <span className="font-bold text-emerald-400 text-sm tabular-nums">
                          {formatMoney(detail.totalAmount, detail.currency)}
                        </span>
                        <span
                          className={`inline-flex px-2.5 py-0.5 rounded-full text-[10px] font-bold ${orderStatusMeta(detail.status).badge}`}
                        >
                          {orderStatusMeta(detail.status).label}
                        </span>
                      </div>
                    </div>
                  </div>

                  {/* Hạng vé */}
                  <div className="space-y-2">
                    <h3 className="text-xs font-bold text-white">Hạng vé đã đặt</h3>
                    <div className="rounded-xl border border-slate-800 overflow-hidden">
                      <table className="w-full text-left">
                        <thead className="bg-slate-900/80 text-slate-400">
                          <tr>
                            <th className="py-2 px-3">Hạng vé</th>
                            <th className="py-2 px-3 text-right">Đơn giá</th>
                            <th className="py-2 px-3 text-center">SL</th>
                            <th className="py-2 px-3 text-right">Thành tiền</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-slate-800/70">
                          {detail.items.map((item) => (
                            <tr key={item.id}>
                              <td className="py-2 px-3 text-white">{item.ticketTypeName}</td>
                              <td className="py-2 px-3 text-right tabular-nums text-slate-300">
                                {formatMoney(item.unitPriceSnapshot, detail.currency)}
                              </td>
                              <td className="py-2 px-3 text-center tabular-nums">{item.quantity}</td>
                              <td className="py-2 px-3 text-right tabular-nums text-emerald-400 font-semibold">
                                {formatMoney(item.unitPriceSnapshot * item.quantity, detail.currency)}
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  </div>

                  {/* Thanh toán */}
                  <div className="space-y-2">
                    <h3 className="text-xs font-bold text-white">Giao dịch thanh toán</h3>
                    {detail.payments.length === 0 ? (
                      <p className="text-slate-500">Chưa phát sinh giao dịch thanh toán.</p>
                    ) : (
                      <div className="space-y-2">
                        {detail.payments.map((p) => (
                          <div
                            key={p.id}
                            className="p-3 rounded-xl bg-slate-900/50 border border-slate-800 flex flex-col sm:flex-row sm:items-center justify-between gap-2"
                          >
                            <div className="space-y-0.5">
                              <p className="text-white font-semibold">
                                {p.provider} · <span className="font-mono text-slate-300">{p.paymentReference}</span>
                              </p>
                              <p className="text-slate-400 text-[11px]">
                                {formatDateTime(p.paidAt ?? p.createdAt)}
                                {p.providerTransactionId ? ` · Mã GD cổng: ${p.providerTransactionId}` : ""}
                              </p>
                              {p.failureReason && (
                                <p className="text-red-400 text-[11px]">Lý do: {p.failureReason}</p>
                              )}
                            </div>
                            <div className="text-left sm:text-right shrink-0">
                              <p className="font-semibold text-emerald-400 tabular-nums">
                                {formatMoney(p.amount, p.currency)}
                              </p>
                              <p className="text-[11px] text-slate-300">
                                {PAYMENT_STATUS_LABELS[p.status] ?? p.status}
                              </p>
                            </div>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>

                  {/* Vé đã phát hành */}
                  <div className="space-y-2">
                    <h3 className="text-xs font-bold text-white flex items-center gap-1.5">
                      <Ticket className="w-3.5 h-3.5 text-emerald-400" />
                      Vé đã phát hành ({detail.tickets.length})
                    </h3>
                    {detail.tickets.length === 0 ? (
                      <p className="text-slate-500">Chưa có vé nào được phát hành.</p>
                    ) : (
                      <div className="rounded-xl border border-slate-800 overflow-hidden">
                        <table className="w-full text-left">
                          <thead className="bg-slate-900/80 text-slate-400">
                            <tr>
                              <th className="py-2 px-3">Mã vé</th>
                              <th className="py-2 px-3">Hạng vé</th>
                              <th className="py-2 px-3">Trạng thái</th>
                              <th className="py-2 px-3">Thời gian soát</th>
                            </tr>
                          </thead>
                          <tbody className="divide-y divide-slate-800/70">
                            {detail.tickets.map((t) => {
                              const meta = TICKET_STATUS_META[t.status] ?? {
                                label: t.status,
                                badge: "bg-slate-800 text-slate-300",
                              };
                              return (
                                <tr key={t.id}>
                                  <td className="py-2 px-3 font-mono text-white">{t.ticketCode}</td>
                                  <td className="py-2 px-3 text-slate-300">{t.ticketTypeName}</td>
                                  <td className="py-2 px-3">
                                    <span className={`inline-flex px-2 py-0.5 rounded-full text-[10px] font-bold ${meta.badge}`}>
                                      {meta.label}
                                    </span>
                                  </td>
                                  <td className="py-2 px-3 text-slate-400 tabular-nums">
                                    {t.usedAt ? formatDateTime(t.usedAt) : "—"}
                                  </td>
                                </tr>
                              );
                            })}
                          </tbody>
                        </table>
                      </div>
                    )}
                  </div>

                  {/* Lịch sử trạng thái */}
                  {detail.statusHistory.length > 0 && (
                    <div className="space-y-2">
                      <h3 className="text-xs font-bold text-white">Lịch sử trạng thái đơn</h3>
                      <div className="space-y-1.5">
                        {detail.statusHistory.map((h, idx) => (
                          <div
                            key={`${h.changedAt}-${idx}`}
                            className="flex items-center justify-between gap-3 px-3 py-2 rounded-lg bg-slate-900/40 border border-slate-800/80"
                          >
                            <span className="text-slate-300">
                              {h.fromStatus
                                ? `${orderStatusMeta(h.fromStatus).label} → ${orderStatusMeta(h.toStatus).label}`
                                : `Tạo đơn (${orderStatusMeta(h.toStatus).label})`}
                            </span>
                            <span className="text-slate-500 tabular-nums">
                              {formatDateTime(h.changedAt)}
                            </span>
                          </div>
                        ))}
                      </div>
                    </div>
                  )}
                </>
              ) : null}
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
