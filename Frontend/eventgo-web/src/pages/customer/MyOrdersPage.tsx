import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import {
  ShoppingBag,
  Loader2,
  AlertCircle,
  RefreshCw,
  Calendar,
  MapPin,
  CreditCard,
  ArrowRight,
  Clock,
  Eye,
  X,
  Ticket,
  User,
  Mail,
  Phone,
} from "lucide-react";
import { getMyOrders, getOrderById } from "../../services/paymentService";
import { resolveMediaUrl } from "../../services/api";
import type { OrderSummaryResponse } from "../../types";

type OrderTab = "all" | "pending" | "paid" | "closed";

function formatDateTime(dateStr: string): string {
  const d = new Date(dateStr);
  const hours = d.getHours().toString().padStart(2, "0");
  const minutes = d.getMinutes().toString().padStart(2, "0");
  const day = d.getDate().toString().padStart(2, "0");
  const month = (d.getMonth() + 1).toString().padStart(2, "0");
  const year = d.getFullYear();
  return `${hours}:${minutes} · ${day}.${month}.${year}`;
}

function getOrderStatusMeta(status: string, isExpired: boolean): {
  label: string;
  className: string;
} {
  if (status === "Paid") {
    return {
      label: "Đã thanh toán",
      className: "bg-emerald-500/10 text-emerald-400 border-emerald-500/20",
    };
  }
  if (status === "PendingPayment") {
    if (isExpired) {
      return {
        label: "Hết hạn thanh toán",
        className: "bg-slate-800 text-slate-400 border-slate-700",
      };
    }
    return {
      label: "Chờ thanh toán",
      className: "bg-amber-500/10 text-amber-400 border-amber-500/20",
    };
  }
  if (status === "Cancelled") {
    return {
      label: "Đã hủy",
      className: "bg-red-500/10 text-red-400 border-red-500/20",
    };
  }
  if (status === "Expired") {
    return {
      label: "Đã hết hạn",
      className: "bg-slate-800 text-slate-400 border-slate-700",
    };
  }
  if (status === "Refunded") {
    return {
      label: "Đã hoàn tiền",
      className: "bg-blue-500/10 text-blue-400 border-blue-500/20",
    };
  }
  return {
    label: status,
    className: "bg-slate-800 text-slate-300 border-slate-700",
  };
}

function getPaymentStatusLabel(status: string): string {
  const map: Record<string, string> = {
    Pending: "Đang chờ xác nhận",
    Succeeded: "Thành công",
    Failed: "Thất bại",
    Cancelled: "Đã hủy",
    Refunded: "Đã hoàn tiền",
  };
  return map[status] ?? status;
}

function formatMoney(amount: number, currency: string): string {
  if (amount === 0) return "Miễn phí";
  const unit = currency?.toUpperCase() === "VND" ? "đ" : ` ${currency}`;
  return `${amount.toLocaleString("vi-VN")}${unit}`;
}

function OrderDetailModal({
  orderId,
  initialOrder,
  onClose,
}: {
  orderId: string;
  initialOrder: OrderSummaryResponse;
  onClose: () => void;
}) {
  const navigate = useNavigate();
  const [order, setOrder] = useState<OrderSummaryResponse>(initialOrder);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);
    getOrderById(orderId)
      .then((data) => {
        if (!cancelled) setOrder(data);
      })
      .catch((err: unknown) => {
        if (!cancelled) {
          setError(
            (err as { message?: string })?.message ??
              "Không thể tải chi tiết đơn hàng.",
          );
        }
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [orderId]);

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") onClose();
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [onClose]);

  const isExpired =
    order.status === "PendingPayment" &&
    new Date(order.expiresAt).getTime() <= Date.now();
  const canPay = order.status === "PendingPayment" && !isExpired;
  const statusMeta = getOrderStatusMeta(order.status, isExpired);

  return (
    <div
      className="fixed inset-0 z-50 bg-black/75 backdrop-blur-sm flex items-center justify-center p-4"
      onClick={onClose}
    >
      <div
        className="bg-[#141922] border border-slate-800 rounded-2xl max-w-2xl w-full max-h-[90vh] overflow-y-auto p-6 space-y-5 shadow-2xl"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="flex items-start justify-between gap-3">
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-lg font-bold text-white">Chi tiết đơn hàng</h2>
              <span
                className={`px-2.5 py-0.5 rounded-full text-[11px] font-bold border ${statusMeta.className}`}
              >
                {statusMeta.label}
              </span>
            </div>
            <p className="text-xs font-mono text-emerald-400 mt-1 break-all">
              {order.orderCode}
            </p>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="p-1.5 rounded-lg text-slate-400 hover:text-white hover:bg-slate-800 transition-colors"
            title="Đóng"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {loading && (
          <div className="flex items-center gap-2 text-xs text-slate-400">
            <Loader2 className="w-3.5 h-3.5 animate-spin text-emerald-400" />
            <span>Đang cập nhật dữ liệu mới nhất…</span>
          </div>
        )}

        {error && (
          <div className="flex items-center gap-2 p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-xs text-red-400">
            <AlertCircle className="w-4 h-4 shrink-0" />
            <span>{error}</span>
          </div>
        )}

        {/* Event Info */}
        <div className="p-4 rounded-xl bg-slate-950/50 border border-slate-800/80 space-y-1.5 text-xs">
          <Link
            to={`/events/${order.eventId}`}
            className="text-sm font-bold text-white hover:text-emerald-400 transition-colors"
          >
            {order.eventTitle}
          </Link>
          <p className="text-slate-400 flex items-center gap-1.5">
            <Calendar className="w-3.5 h-3.5 text-slate-500" />
            <span>{formatDateTime(order.eventStartsAt)}</span>
          </p>
          <p className="text-slate-400 flex items-center gap-1.5">
            <MapPin className="w-3.5 h-3.5 text-slate-500" />
            <span>
              {order.venueName}, {order.city}
            </span>
          </p>
        </div>

        {/* Customer Info */}
        <div className="grid grid-cols-1 sm:grid-cols-3 gap-3 text-xs">
          <div className="p-3 rounded-xl bg-slate-950/40 border border-slate-800/80">
            <p className="text-slate-500 flex items-center gap-1 mb-1">
              <User className="w-3 h-3" /> Người nhận
            </p>
            <p className="font-semibold text-white truncate">
              {order.customerName}
            </p>
          </div>
          <div className="p-3 rounded-xl bg-slate-950/40 border border-slate-800/80">
            <p className="text-slate-500 flex items-center gap-1 mb-1">
              <Mail className="w-3 h-3" /> Email
            </p>
            <p className="font-semibold text-white truncate">
              {order.customerEmail}
            </p>
          </div>
          <div className="p-3 rounded-xl bg-slate-950/40 border border-slate-800/80">
            <p className="text-slate-500 flex items-center gap-1 mb-1">
              <Phone className="w-3 h-3" /> Số điện thoại
            </p>
            <p className="font-semibold text-white truncate">
              {order.customerPhone}
            </p>
          </div>
        </div>

        {/* Order Items */}
        <div className="rounded-xl border border-slate-800 overflow-hidden">
          <table className="w-full text-left text-xs">
            <thead>
              <tr className="bg-slate-900/70 border-b border-slate-800 text-slate-400">
                <th className="py-2.5 px-3.5 font-semibold">Hạng vé</th>
                <th className="py-2.5 px-3.5 font-semibold text-right">Đơn giá</th>
                <th className="py-2.5 px-3.5 font-semibold text-center">SL</th>
                <th className="py-2.5 px-3.5 font-semibold text-right">Thành tiền</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-800/60 text-slate-300">
              {order.items.map((item) => (
                <tr key={item.id}>
                  <td className="py-2.5 px-3.5 font-medium text-white">
                    {item.ticketTypeName}
                  </td>
                  <td className="py-2.5 px-3.5 text-right">
                    {formatMoney(item.unitPriceSnapshot, order.currency)}
                  </td>
                  <td className="py-2.5 px-3.5 text-center">{item.quantity}</td>
                  <td className="py-2.5 px-3.5 text-right font-semibold text-white">
                    {formatMoney(
                      item.unitPriceSnapshot * item.quantity,
                      order.currency,
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
            <tfoot>
              <tr className="bg-slate-900/50 border-t border-slate-800">
                <td
                  colSpan={3}
                  className="py-3 px-3.5 font-semibold text-slate-300 text-right"
                >
                  Tổng cộng:
                </td>
                <td className="py-3 px-3.5 text-right text-sm font-extrabold text-emerald-400">
                  {formatMoney(order.totalAmount, order.currency)}
                </td>
              </tr>
            </tfoot>
          </table>
        </div>

        {/* Latest Payment & Timestamps */}
        <div className="p-4 rounded-xl bg-slate-950/50 border border-slate-800/80 space-y-2 text-xs">
          <p className="font-bold text-white flex items-center gap-1.5">
            <CreditCard className="w-4 h-4 text-emerald-400" />
            <span>Thông tin thanh toán gần nhất</span>
          </p>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-slate-300">
            <div className="flex justify-between gap-2">
              <span className="text-slate-500">Ngày tạo đơn:</span>
              <span>{formatDateTime(order.createdAt)}</span>
            </div>
            <div className="flex justify-between gap-2">
              <span className="text-slate-500">Hạn thanh toán:</span>
              <span>{formatDateTime(order.expiresAt)}</span>
            </div>
            {order.latestPayment ? (
              <>
                <div className="flex justify-between gap-2">
                  <span className="text-slate-500">Cổng thanh toán:</span>
                  <span className="font-medium text-white">
                    {order.latestPayment.provider}
                  </span>
                </div>
                <div className="flex justify-between gap-2">
                  <span className="text-slate-500">Trạng thái GD:</span>
                  <span className="font-medium text-white">
                    {getPaymentStatusLabel(order.latestPayment.status)}
                  </span>
                </div>
                <div className="flex justify-between gap-2 sm:col-span-2">
                  <span className="text-slate-500">Mã tham chiếu:</span>
                  <span className="font-mono text-slate-200 truncate">
                    {order.latestPayment.paymentReference}
                  </span>
                </div>
                {order.latestPayment.paidAt && (
                  <div className="flex justify-between gap-2 sm:col-span-2">
                    <span className="text-slate-500">Thanh toán lúc:</span>
                    <span className="text-emerald-400">
                      {formatDateTime(order.latestPayment.paidAt)}
                    </span>
                  </div>
                )}
                {order.latestPayment.failureReason && (
                  <div className="flex justify-between gap-2 sm:col-span-2 text-red-400">
                    <span className="text-slate-500">Lý do lỗi:</span>
                    <span>{order.latestPayment.failureReason}</span>
                  </div>
                )}
              </>
            ) : (
              <p className="text-slate-500 sm:col-span-2">
                Chưa có giao dịch thanh toán nào được khởi tạo.
              </p>
            )}
          </div>
        </div>

        <div className="flex flex-wrap items-center justify-end gap-2 pt-1">
          <button
            type="button"
            onClick={onClose}
            className="px-4 py-2 rounded-xl bg-slate-800 hover:bg-slate-700 text-white text-xs font-medium transition-colors"
          >
            Đóng
          </button>
          {order.status === "Paid" && (
            <Link
              to="/my-tickets"
              className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors"
            >
              <Ticket className="w-3.5 h-3.5" />
              <span>Xem vé của tôi</span>
            </Link>
          )}
          {canPay && (
            <button
              type="button"
              onClick={() => navigate(`/checkout?orderId=${order.id}`)}
              className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors"
            >
              <CreditCard className="w-3.5 h-3.5" />
              <span>Tiếp tục thanh toán</span>
            </button>
          )}
        </div>
      </div>
    </div>
  );
}

export const MyOrdersPage = () => {
  const navigate = useNavigate();
  const [orders, setOrders] = useState<OrderSummaryResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [activeTab, setActiveTab] = useState<OrderTab>("all");
  const [selectedOrder, setSelectedOrder] =
    useState<OrderSummaryResponse | null>(null);

  const loadOrders = useCallback(() => {
    setLoading(true);
    setError(null);
    getMyOrders()
      .then(setOrders)
      .catch((err: unknown) => {
        setError(
          (err as { message?: string })?.message ??
            "Không thể tải danh sách đơn hàng.",
        );
      })
      .finally(() => setLoading(false));
  }, []);

  useEffect(() => {
    loadOrders();
  }, [loadOrders]);

  const now = Date.now();

  const counts = useMemo(() => {
    let pending = 0;
    let paid = 0;
    let closed = 0;
    for (const o of orders) {
      if (o.status === "PendingPayment") pending += 1;
      else if (o.status === "Paid") paid += 1;
      else closed += 1;
    }
    return { all: orders.length, pending, paid, closed };
  }, [orders]);

  const filteredOrders = useMemo(() => {
    return orders.filter((o) => {
      if (activeTab === "pending") return o.status === "PendingPayment";
      if (activeTab === "paid") return o.status === "Paid";
      if (activeTab === "closed")
        return o.status !== "PendingPayment" && o.status !== "Paid";
      return true;
    });
  }, [orders, activeTab]);

  return (
    <div className="max-w-5xl mx-auto px-4 py-8 space-y-6">
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl sm:text-3xl font-bold text-white flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-emerald-500/10 border border-emerald-500/20 flex items-center justify-center text-emerald-400">
              <ShoppingBag className="w-5 h-5" />
            </div>
            <span>Đơn hàng của tôi</span>
          </h1>
          <p className="text-sm text-slate-400 mt-1.5 ml-13">
            Theo dõi lịch sử đặt vé, trạng thái thanh toán và hoàn tất các đơn
            chờ xử lý.
          </p>
        </div>

        <button
          type="button"
          onClick={loadOrders}
          disabled={loading}
          className="inline-flex items-center gap-2 px-3.5 py-2 rounded-xl bg-slate-900 border border-slate-800 hover:bg-slate-800 text-slate-300 text-xs font-medium transition-colors self-start sm:self-center disabled:opacity-50"
        >
          <RefreshCw className={`w-3.5 h-3.5 ${loading ? "animate-spin" : ""}`} />
          <span>Làm mới</span>
        </button>
      </div>

      {/* Filter Tabs */}
      <div className="flex flex-wrap items-center gap-1.5 p-1 rounded-xl bg-slate-900/80 border border-slate-800 w-fit">
        {(
          [
            { id: "all", label: `Tất cả (${counts.all})` },
            { id: "pending", label: `Chờ thanh toán (${counts.pending})` },
            { id: "paid", label: `Đã thanh toán (${counts.paid})` },
            { id: "closed", label: `Đã hủy / Hết hạn (${counts.closed})` },
          ] as const
        ).map((tab) => (
          <button
            key={tab.id}
            type="button"
            onClick={() => setActiveTab(tab.id)}
            className={`px-3.5 py-1.5 rounded-lg text-xs font-semibold transition-colors ${
              activeTab === tab.id
                ? "bg-emerald-500/15 text-emerald-400 border border-emerald-500/30"
                : "text-slate-400 hover:text-white border border-transparent"
            }`}
          >
            {tab.label}
          </button>
        ))}
      </div>

      {loading && (
        <div className="flex items-center justify-center py-16 gap-3 text-slate-400">
          <Loader2 className="w-5 h-5 animate-spin text-emerald-400" />
          <span className="text-sm">Đang tải danh sách đơn hàng…</span>
        </div>
      )}

      {error && !loading && (
        <div className="flex items-center justify-center py-12 gap-2 p-4 rounded-2xl bg-red-500/10 border border-red-500/20 text-red-400 text-sm">
          <AlertCircle className="w-5 h-5 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      {!loading && !error && filteredOrders.length === 0 && (
        <div className="bg-slate-900/60 border border-slate-800 rounded-2xl p-12 text-center space-y-3">
          <div className="w-12 h-12 rounded-2xl bg-slate-800/80 border border-slate-700/60 flex items-center justify-center mx-auto text-slate-500">
            <ShoppingBag className="w-5 h-5" />
          </div>
          <p className="text-sm text-slate-400">
            {orders.length === 0
              ? "Bạn chưa có đơn hàng nào."
              : "Không có đơn hàng nào trong mục này."}
          </p>
          <Link
            to="/"
            className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors"
          >
            <span>Khám phá sự kiện</span>
            <ArrowRight className="w-3.5 h-3.5" />
          </Link>
        </div>
      )}

      {!loading && !error && filteredOrders.length > 0 && (
        <div className="space-y-4">
          {filteredOrders.map((order) => {
            const isExpired =
              order.status === "PendingPayment" &&
              new Date(order.expiresAt).getTime() <= now;
            const canPay = order.status === "PendingPayment" && !isExpired;
            const statusMeta = getOrderStatusMeta(order.status, isExpired);
            const coverUrl = resolveMediaUrl(order.eventCoverImageUrl);

            return (
              <div
                key={order.id}
                className="bg-slate-900/60 border border-slate-800 hover:border-slate-700 rounded-2xl p-5 transition-colors space-y-4"
              >
                {/* Top row: Order code + status */}
                <div className="flex flex-wrap items-center justify-between gap-2 pb-3 border-b border-slate-800/80">
                  <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs">
                    <span className="font-mono text-emerald-400 font-semibold">
                      {order.orderCode}
                    </span>
                    <span className="text-slate-500">
                      Đặt lúc: {formatDateTime(order.createdAt)}
                    </span>
                  </div>
                  <span
                    className={`px-2.5 py-0.5 rounded-full text-[11px] font-bold border ${statusMeta.className}`}
                  >
                    {statusMeta.label}
                  </span>
                </div>

                {/* Middle: Event & Items */}
                <div className="flex flex-col sm:flex-row gap-4">
                  <Link
                    to={`/events/${order.eventId}`}
                    className="sm:w-36 aspect-video sm:aspect-[16/10] shrink-0 rounded-xl overflow-hidden bg-gradient-to-br from-slate-800 to-emerald-950/40 flex items-center justify-center"
                  >
                    {coverUrl ? (
                      <img
                        src={coverUrl}
                        alt={order.eventTitle}
                        className="w-full h-full object-cover"
                      />
                    ) : (
                      <Calendar className="w-6 h-6 text-emerald-400/60" />
                    )}
                  </Link>

                  <div className="flex-1 min-w-0 space-y-2">
                    <Link
                      to={`/events/${order.eventId}`}
                      className="font-bold text-base text-white hover:text-emerald-400 transition-colors line-clamp-1"
                    >
                      {order.eventTitle}
                    </Link>
                    <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-slate-400">
                      <span className="flex items-center gap-1.5">
                        <Calendar className="w-3.5 h-3.5 text-slate-500" />
                        {formatDateTime(order.eventStartsAt)}
                      </span>
                      <span className="flex items-center gap-1.5">
                        <MapPin className="w-3.5 h-3.5 text-slate-500" />
                        {order.venueName}, {order.city}
                      </span>
                    </div>

                    <div className="space-y-1 pt-1 text-xs">
                      {order.items.map((item) => (
                        <div
                          key={item.id}
                          className="flex items-center justify-between gap-2 text-slate-300"
                        >
                          <span className="truncate">
                            {item.ticketTypeName} ×{" "}
                            <span className="font-semibold text-white">
                              {item.quantity}
                            </span>
                          </span>
                          <span className="shrink-0 text-slate-400">
                            {formatMoney(
                              item.unitPriceSnapshot * item.quantity,
                              order.currency,
                            )}
                          </span>
                        </div>
                      ))}
                    </div>

                    {order.latestPayment && (
                      <p className="text-[11px] text-slate-400 flex flex-wrap items-center gap-1.5 pt-1">
                        <CreditCard className="w-3.5 h-3.5 text-slate-500" />
                        <span>
                          GD gần nhất:{" "}
                          <span className="text-slate-200 font-medium">
                            {order.latestPayment.provider}
                          </span>{" "}
                          — {getPaymentStatusLabel(order.latestPayment.status)}
                        </span>
                      </p>
                    )}

                    {canPay && (
                      <p className="text-[11px] text-amber-400 flex items-center gap-1.5">
                        <Clock className="w-3.5 h-3.5" />
                        <span>Hạn thanh toán: {formatDateTime(order.expiresAt)}</span>
                      </p>
                    )}
                  </div>
                </div>

                {/* Bottom row: Total + Actions */}
                <div className="flex flex-wrap items-center justify-between gap-3 pt-3 border-t border-slate-800/80">
                  <div className="text-xs text-slate-400">
                    Tổng thanh toán:{" "}
                    <span className="text-base font-extrabold text-emerald-400 ml-1">
                      {formatMoney(order.totalAmount, order.currency)}
                    </span>
                  </div>

                  <div className="flex flex-wrap items-center gap-2">
                    <button
                      type="button"
                      onClick={() => setSelectedOrder(order)}
                      className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-200 text-xs font-medium transition-colors"
                    >
                      <Eye className="w-3.5 h-3.5" />
                      <span>Xem chi tiết</span>
                    </button>

                    {order.status === "Paid" && (
                      <Link
                        to="/my-tickets"
                        className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-emerald-500/10 hover:bg-emerald-500/20 text-emerald-400 border border-emerald-500/20 text-xs font-semibold transition-colors"
                      >
                        <Ticket className="w-3.5 h-3.5" />
                        <span>Xem vé</span>
                      </Link>
                    )}

                    {canPay && (
                      <button
                        type="button"
                        onClick={() => navigate(`/checkout?orderId=${order.id}`)}
                        className="inline-flex items-center gap-1.5 px-3.5 py-1.5 rounded-lg bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors"
                      >
                        <CreditCard className="w-3.5 h-3.5" />
                        <span>Tiếp tục thanh toán</span>
                      </button>
                    )}
                  </div>
                </div>
              </div>
            );
          })}
        </div>
      )}

      {selectedOrder && (
        <OrderDetailModal
          orderId={selectedOrder.id}
          initialOrder={selectedOrder}
          onClose={() => setSelectedOrder(null)}
        />
      )}
    </div>
  );
};
