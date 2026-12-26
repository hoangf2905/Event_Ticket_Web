import { useEffect, useRef, useState } from "react";
import { useLocation, useNavigate, useSearchParams } from "react-router-dom";
import {
  ShieldCheck,
  CreditCard,
  ArrowLeft,
  CheckCircle2,
  Loader2,
  AlertCircle,
  Copy,
  Check,
  QrCode,
  Clock,
} from "lucide-react";
import { useAuthStore } from "../../stores/useAuthStore";
import { checkoutSchema } from "../../schemas/authSchemas";
import {
  createOrder,
  createPayment,
  createReservation,
  getOrderById,
  getPaymentStatus,
  notifyPaymentPaid,
} from "../../services/paymentService";
import type {
  CreatePaymentResponse,
  EventResponse,
  OrderSummaryResponse,
  TicketTypeResponse,
} from "../../types";

type CheckoutStage =
  | "idle"
  | "creating"
  | "pending"
  | "confirming"
  | "success";

interface CheckoutLocationState {
  event?: EventResponse;
  tier?: TicketTypeResponse;
  quantity?: number;
  totalPrice?: number;
  orderId?: string;
}

function generateIdempotencyKey(): string {
  if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
    return crypto.randomUUID();
  }
  return `${Date.now()}-${Math.random().toString(36).slice(2, 12)}`;
}

export const CheckoutPage = () => {
  const location = useLocation();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const { user } = useAuthStore();
  const state = location.state as CheckoutLocationState | null;

  const event = state?.event;
  const tier = state?.tier;
  const quantity = state?.quantity ?? 1;
  const resumeOrderId =
    !event || !tier
      ? (searchParams.get("orderId") ?? state?.orderId ?? null)
      : null;

  const [existingOrder, setExistingOrder] =
    useState<OrderSummaryResponse | null>(null);
  const [loadingOrder, setLoadingOrder] = useState(Boolean(resumeOrderId));
  const [orderLoadError, setOrderLoadError] = useState<string | null>(null);

  const [fullName, setFullName] = useState(user?.fullName ?? "");
  const [email, setEmail] = useState(user?.email ?? "");
  const [phone, setPhone] = useState(user?.phoneNumber ?? "");
  const [fieldErrors, setFieldErrors] = useState<{
    fullName?: string;
    email?: string;
    phone?: string;
  }>({});
  const [touchedFields, setTouchedFields] = useState<{
    fullName?: boolean;
    email?: boolean;
    phone?: boolean;
  }>({});
  const [paymentMethod, setPaymentMethod] = useState<"VNPAY" | "MOMO" | "BANK">("VNPAY");

  const [stage, setStage] = useState<CheckoutStage>("idle");
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [payment, setPayment] = useState<CreatePaymentResponse | null>(null);
  const [copiedField, setCopiedField] = useState<string | null>(null);
  const [remainingSeconds, setRemainingSeconds] = useState<number | null>(null);

  const idempotencyKeyRef = useRef<string>(generateIdempotencyKey());
  const orderIdRef = useRef<string | null>(resumeOrderId);
  const pollTimerRef = useRef<number | null>(null);

  const displayEventTitle = event?.title ?? existingOrder?.eventTitle ?? "";
  const displayTierSummary = tier
    ? `${tier.name} (x${quantity})`
    : (existingOrder?.items
        .map((i) => `${i.ticketTypeName} (x${i.quantity})`)
        .join(", ") ?? "");
  const totalPrice = tier
    ? tier.price * quantity
    : (existingOrder?.totalAmount ?? state?.totalPrice ?? 0);

  useEffect(() => {
    if (!resumeOrderId) {
      setExistingOrder(null);
      setLoadingOrder(false);
      setOrderLoadError(null);
      return;
    }

    let cancelled = false;
    setLoadingOrder(true);
    setOrderLoadError(null);
    orderIdRef.current = resumeOrderId;

    getOrderById(resumeOrderId)
      .then((order) => {
        if (cancelled) return;
        setExistingOrder(order);
        setFullName(order.customerName);
        setEmail(order.customerEmail);
        setPhone(order.customerPhone);
        if (order.status === "Paid") {
          setStage("success");
        } else if (order.status !== "PendingPayment") {
          setOrderLoadError(
            "Đơn hàng này không còn ở trạng thái chờ thanh toán.",
          );
        } else if (new Date(order.expiresAt).getTime() <= Date.now()) {
          setOrderLoadError(
            "Đơn hàng đã hết thời hạn thanh toán. Vui lòng đặt vé lại.",
          );
        }
      })
      .catch((err: unknown) => {
        if (cancelled) return;
        setOrderLoadError(
          (err as { message?: string })?.message ??
            "Không tìm thấy đơn hàng cần thanh toán.",
        );
      })
      .finally(() => {
        if (!cancelled) setLoadingOrder(false);
      });

    return () => {
      cancelled = true;
    };
  }, [resumeOrderId]);

  useEffect(() => {
    return () => {
      if (pollTimerRef.current !== null) {
        window.clearInterval(pollTimerRef.current);
      }
    };
  }, []);

  useEffect(() => {
    if (!payment?.expiresAt || (stage !== "pending" && stage !== "confirming")) {
      setRemainingSeconds(null);
      return;
    }

    const updateRemaining = () => {
      const diff = Math.max(
        0,
        Math.floor((new Date(payment.expiresAt).getTime() - Date.now()) / 1000),
      );
      setRemainingSeconds(diff);
    };

    updateRemaining();
    const timer = window.setInterval(updateRemaining, 1000);
    return () => window.clearInterval(timer);
  }, [payment?.expiresAt, stage]);

  if (loadingOrder) {
    return (
      <div className="max-w-lg mx-auto px-4 py-16 text-center space-y-4">
        <Loader2 className="w-8 h-8 text-emerald-400 animate-spin mx-auto" />
        <p className="text-sm text-slate-400">Đang tải thông tin đơn hàng…</p>
      </div>
    );
  }

  if (orderLoadError) {
    return (
      <div className="max-w-lg mx-auto px-4 py-16 text-center space-y-5">
        <div className="w-16 h-16 rounded-full bg-red-500/10 text-red-400 mx-auto flex items-center justify-center">
          <AlertCircle className="w-8 h-8" />
        </div>
        <div className="space-y-2">
          <h1 className="text-xl font-bold text-white">Không thể thanh toán đơn hàng</h1>
          <p className="text-sm text-slate-400">{orderLoadError}</p>
        </div>
        <div className="flex items-center justify-center gap-3">
          <button
            type="button"
            onClick={() => navigate("/my-orders")}
            className="px-5 py-2.5 rounded-xl bg-slate-800 hover:bg-slate-700 text-white font-semibold text-sm transition-colors"
          >
            Xem đơn hàng của tôi
          </button>
          <button
            type="button"
            onClick={() => navigate("/")}
            className="px-5 py-2.5 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-sm transition-colors"
          >
            Khám phá sự kiện
          </button>
        </div>
      </div>
    );
  }

  if ((!event || !tier) && !existingOrder) {
    return (
      <div className="max-w-lg mx-auto px-4 py-16 text-center space-y-5">
        <div className="w-16 h-16 rounded-full bg-slate-800 text-slate-400 mx-auto flex items-center justify-center">
          <QrCode className="w-8 h-8" />
        </div>
        <div className="space-y-2">
          <h1 className="text-xl font-bold text-white">Chưa có thông tin đặt vé</h1>
          <p className="text-sm text-slate-400">
            Vui lòng chọn sự kiện và hạng vé trước khi tiến hành thanh toán.
          </p>
        </div>
        <button
          type="button"
          onClick={() => navigate("/")}
          className="px-6 py-2.5 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-sm transition-colors"
        >
          Khám phá sự kiện
        </button>
      </div>
    );
  }

  const handleCopy = async (label: string, value: string) => {
    try {
      await navigator.clipboard.writeText(value);
      setCopiedField(label);
      window.setTimeout(() => setCopiedField(null), 1800);
    } catch {
      // Clipboard API may be unavailable in restricted contexts
    }
  };

  const validateField = (
    field: "fullName" | "email" | "phone",
    value: string,
  ): string | undefined => {
    const result = checkoutSchema.shape[field].safeParse(value);
    return result.success ? undefined : result.error.issues[0]?.message;
  };

  const handleFieldBlur = (
    field: "fullName" | "email" | "phone",
    value: string,
  ) => {
    setTouchedFields((prev) => ({ ...prev, [field]: true }));
    setFieldErrors((prev) => ({ ...prev, [field]: validateField(field, value) }));
  };

  const handleFieldChange = (
    field: "fullName" | "email" | "phone",
    value: string,
    setter: (v: string) => void,
  ) => {
    setter(value);
    if (touchedFields[field]) {
      setFieldErrors((prev) => ({ ...prev, [field]: validateField(field, value) }));
    }
  };

  const handleCreatePayment = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMsg(null);

    if (!orderIdRef.current) {
      const parsed = checkoutSchema.safeParse({ fullName, email, phone });
      if (!parsed.success) {
        const nextErrors: { fullName?: string; email?: string; phone?: string } = {};
        for (const issue of parsed.error.issues) {
          const key = issue.path[0] as keyof typeof nextErrors;
          if (!nextErrors[key]) nextErrors[key] = issue.message;
        }
        setTouchedFields({ fullName: true, email: true, phone: true });
        setFieldErrors(nextErrors);
        setErrorMsg("Vui lòng kiểm tra lại thông tin người nhận vé.");
        return;
      }
      setFieldErrors({});
    }

    setStage("creating");
    try {
      let orderId = orderIdRef.current;
      if (!orderId) {
        if (!event || !tier) {
          setErrorMsg("Thiếu thông tin đặt vé.");
          setStage("idle");
          return;
        }
        const reservation = await createReservation(
          event.id,
          tier.id,
          quantity,
          idempotencyKeyRef.current,
        );
        const order = await createOrder(
          reservation.id,
          fullName.trim(),
          email.trim(),
          phone.trim(),
        );
        orderId = order.id;
        orderIdRef.current = order.id;
      }

      const createdPayment = await createPayment(orderId, paymentMethod);
      setPayment(createdPayment);

      if (createdPayment.status === "SUCCESS") {
        setStage("success");
      } else {
        setStage("pending");
      }
    } catch (err: unknown) {
      const msg =
        (err as { message?: string })?.message ||
        "Không thể khởi tạo giao dịch thanh toán.";
      setErrorMsg(msg);
      setStage("idle");
    }
  };

  const handleNotifyPaid = async () => {
    if (!payment) return;
    setErrorMsg(null);
    setStage("confirming");

    if (pollTimerRef.current !== null) {
      window.clearInterval(pollTimerRef.current);
      pollTimerRef.current = null;
    }

    try {
      const notifyResult = await notifyPaymentPaid(payment.orderId);
      if (notifyResult.status === "SUCCESS") {
        setStage("success");
        return;
      }

      let attempts = 0;
      pollTimerRef.current = window.setInterval(async () => {
        attempts += 1;
        try {
          const statusRes = await getPaymentStatus(payment.orderId);
          if (statusRes.status === "SUCCESS") {
            if (pollTimerRef.current !== null) {
              window.clearInterval(pollTimerRef.current);
              pollTimerRef.current = null;
            }
            setStage("success");
          } else if (
            statusRes.status === "FAILED" ||
            statusRes.status === "EXPIRED" ||
            statusRes.status === "CANCELLED"
          ) {
            if (pollTimerRef.current !== null) {
              window.clearInterval(pollTimerRef.current);
              pollTimerRef.current = null;
            }
            setErrorMsg(
              statusRes.status === "EXPIRED"
                ? "Đơn hàng đã hết thời hạn thanh toán. Vui lòng đặt vé lại."
                : "Giao dịch thanh toán không thành công.",
            );
            setStage("pending");
          } else if (attempts >= 15) {
            if (pollTimerRef.current !== null) {
              window.clearInterval(pollTimerRef.current);
              pollTimerRef.current = null;
            }
            setErrorMsg("Hết thời gian chờ xác nhận. Vui lòng nhấn kiểm tra lại.");
            setStage("pending");
          }
        } catch (err: unknown) {
          if (pollTimerRef.current !== null) {
            window.clearInterval(pollTimerRef.current);
            pollTimerRef.current = null;
          }
          setErrorMsg(
            (err as { message?: string })?.message ||
              "Lỗi khi kiểm tra trạng thái thanh toán.",
          );
          setStage("pending");
        }
      }, 2000);
    } catch (err: unknown) {
      setErrorMsg(
        (err as { message?: string })?.message ||
          "Không thể xác nhận thanh toán với PaymentGate.",
      );
      setStage("pending");
    }
  };

  const formatCountdown = (seconds: number): string => {
    const m = Math.floor(seconds / 60)
      .toString()
      .padStart(2, "0");
    const s = (seconds % 60).toString().padStart(2, "0");
    return `${m}:${s}`;
  };

  if (stage === "success") {
    return (
      <div className="max-w-md mx-auto px-4 py-16 text-center space-y-6">
        <div className="w-16 h-16 rounded-full bg-emerald-500/20 text-emerald-400 mx-auto flex items-center justify-center ring-8 ring-emerald-500/10">
          <CheckCircle2 className="w-10 h-10" />
        </div>
        <div className="space-y-2">
          <h1 className="text-2xl font-bold text-white">Thanh toán thành công!</h1>
          <p className="text-sm text-slate-400">
            Vé của bạn đã được xác nhận và phát hành. Email xác nhận gửi tới{" "}
            <span className="text-emerald-400 font-medium">{email}</span>
          </p>
        </div>

        <div className="bg-[#141922] p-4 rounded-xl border border-slate-800 text-left text-xs space-y-2 text-slate-300">
          <div className="flex justify-between">
            <span className="text-slate-400">Sự kiện:</span>
            <span className="font-semibold text-white text-right max-w-[60%]">
              {displayEventTitle}
            </span>
          </div>
          {(payment?.bookingId || existingOrder?.orderCode) && (
            <div className="flex justify-between">
              <span className="text-slate-400">Mã đơn hàng:</span>
              <span className="font-mono text-emerald-400">
                {payment?.bookingId ?? existingOrder?.orderCode}
              </span>
            </div>
          )}
          <div className="flex justify-between">
            <span className="text-slate-400">Hạng vé:</span>
            <span className="font-semibold text-white text-right max-w-[60%]">
              {displayTierSummary}
            </span>
          </div>
          <div className="flex justify-between">
            <span className="text-slate-400">Tổng thanh toán:</span>
            <span className="font-semibold text-emerald-400">
              {totalPrice === 0 ? "Miễn phí" : `${totalPrice.toLocaleString("vi-VN")}đ`}
            </span>
          </div>
          <div className="flex justify-between">
            <span className="text-slate-400">Cổng thanh toán:</span>
            <span>{paymentMethod} (PaymentGate)</span>
          </div>
        </div>

        <button
          onClick={() => navigate("/my-tickets")}
          className="w-full py-3 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-sm transition-colors"
        >
          Xem vé của tôi ngay
        </button>
      </div>
    );
  }

  return (
    <div className="max-w-4xl mx-auto px-4 py-8">
      <button
        onClick={() => navigate(-1)}
        className="flex items-center gap-2 text-xs text-slate-400 hover:text-white mb-6"
      >
        <ArrowLeft className="w-4 h-4" />
        <span>Quay lại sự kiện</span>
      </button>

      {errorMsg && (
        <div className="mb-6 p-4 rounded-xl bg-red-500/10 border border-red-500/30 text-red-400 text-xs flex items-center gap-3">
          <AlertCircle className="w-5 h-5 shrink-0" />
          <span>{errorMsg}</span>
        </div>
      )}

      <div className="grid grid-cols-1 lg:grid-cols-3 gap-8">
        {/* Left: Form OR QR PaymentGate screen */}
        <div className="lg:col-span-2 space-y-6">
          {(stage === "idle" || stage === "creating") && (
            <form onSubmit={handleCreatePayment} noValidate className="space-y-6">
              {/* Info */}
              <div className="bg-[#141922] p-6 rounded-2xl border border-slate-800 space-y-4">
                <h2 className="text-base font-bold text-white">
                  1. Thông tin người nhận vé
                </h2>
                <div className="space-y-3">
                  <div>
                    <label
                      htmlFor="checkout-fullname"
                      className="block text-xs text-slate-400 mb-1"
                    >
                      Họ và tên <span className="text-red-400">*</span>
                    </label>
                    <input
                      id="checkout-fullname"
                      type="text"
                      maxLength={150}
                      autoComplete="name"
                      value={fullName}
                      onChange={(e) =>
                        handleFieldChange("fullName", e.target.value, setFullName)
                      }
                      onBlur={(e) => handleFieldBlur("fullName", e.target.value)}
                      aria-invalid={Boolean(fieldErrors.fullName)}
                      placeholder="Nhập họ và tên người nhận vé"
                      className={`w-full bg-slate-900 border rounded-lg px-3.5 py-2 text-sm text-white placeholder:text-slate-500 focus:outline-none transition-colors ${
                        fieldErrors.fullName
                          ? "border-red-500 focus:border-red-500"
                          : "border-slate-700 focus:border-emerald-500"
                      }`}
                    />
                    {fieldErrors.fullName && (
                      <p role="alert" className="mt-1 text-xs text-red-400">
                        {fieldErrors.fullName}
                      </p>
                    )}
                  </div>
                  <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                    <div>
                      <label
                        htmlFor="checkout-email"
                        className="block text-xs text-slate-400 mb-1"
                      >
                        Email nhận vé <span className="text-red-400">*</span>
                      </label>
                      <input
                        id="checkout-email"
                        type="email"
                        maxLength={256}
                        autoComplete="email"
                        value={email}
                        onChange={(e) =>
                          handleFieldChange("email", e.target.value, setEmail)
                        }
                        onBlur={(e) => handleFieldBlur("email", e.target.value)}
                        aria-invalid={Boolean(fieldErrors.email)}
                        placeholder="email@domain.com"
                        className={`w-full bg-slate-900 border rounded-lg px-3.5 py-2 text-sm text-white placeholder:text-slate-500 focus:outline-none transition-colors ${
                          fieldErrors.email
                            ? "border-red-500 focus:border-red-500"
                            : "border-slate-700 focus:border-emerald-500"
                        }`}
                      />
                      {fieldErrors.email && (
                        <p role="alert" className="mt-1 text-xs text-red-400">
                          {fieldErrors.email}
                        </p>
                      )}
                    </div>
                    <div>
                      <label
                        htmlFor="checkout-phone"
                        className="block text-xs text-slate-400 mb-1"
                      >
                        Số điện thoại <span className="text-red-400">*</span>
                      </label>
                      <input
                        id="checkout-phone"
                        type="tel"
                        inputMode="numeric"
                        maxLength={11}
                        autoComplete="tel"
                        value={phone}
                        onChange={(e) =>
                          handleFieldChange("phone", e.target.value, setPhone)
                        }
                        onBlur={(e) => handleFieldBlur("phone", e.target.value)}
                        aria-invalid={Boolean(fieldErrors.phone)}
                        placeholder="0912345678"
                        className={`w-full bg-slate-900 border rounded-lg px-3.5 py-2 text-sm text-white placeholder:text-slate-500 focus:outline-none transition-colors ${
                          fieldErrors.phone
                            ? "border-red-500 focus:border-red-500"
                            : "border-slate-700 focus:border-emerald-500"
                        }`}
                      />
                      {fieldErrors.phone && (
                        <p role="alert" className="mt-1 text-xs text-red-400">
                          {fieldErrors.phone}
                        </p>
                      )}
                    </div>
                  </div>
                </div>
              </div>

              {/* Payment Method */}
              <div className="bg-[#141922] p-6 rounded-2xl border border-slate-800 space-y-4">
                <h2 className="text-base font-bold text-white">
                  2. Phương thức thanh toán (PaymentGate VietQR)
                </h2>
                <div className="grid grid-cols-3 gap-3">
                  {(["VNPAY", "MOMO", "BANK"] as const).map((method) => (
                    <div
                      key={method}
                      onClick={() => setPaymentMethod(method)}
                      className={`p-3.5 rounded-xl border text-center cursor-pointer transition-all ${
                        paymentMethod === method
                          ? "border-emerald-500 bg-emerald-500/10 text-white font-bold"
                          : "border-slate-800 bg-slate-900/60 text-slate-400 hover:border-slate-700"
                      }`}
                    >
                      <CreditCard className="w-5 h-5 mx-auto mb-1.5 opacity-80" />
                      <span className="text-xs">{method}</span>
                    </div>
                  ))}
                </div>
              </div>

              <button
                type="submit"
                disabled={stage === "creating"}
                className="w-full py-3.5 rounded-xl bg-emerald-500 hover:bg-emerald-400 disabled:opacity-60 text-slate-950 font-bold text-sm transition-all shadow-lg shadow-emerald-500/20 flex items-center justify-center gap-2"
              >
                {stage === "creating" ? (
                  <>
                    <Loader2 className="w-4 h-4 animate-spin" />
                    <span>Đang giữ vé & tạo mã thanh toán...</span>
                  </>
                ) : (
                  <span>
                    {totalPrice === 0
                      ? "Xác nhận nhận vé miễn phí"
                      : `Tạo mã QR thanh toán ${totalPrice.toLocaleString("vi-VN")}đ`}
                  </span>
                )}
              </button>
            </form>
          )}

          {(stage === "pending" || stage === "confirming") && payment && (
            <div className="bg-[#141922] p-6 rounded-2xl border border-slate-800 space-y-6">
              <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-800 pb-4">
                <div>
                  <h2 className="text-base font-bold text-white flex items-center gap-2">
                    <QrCode className="w-5 h-5 text-emerald-400" />
                    Quét mã VietQR để thanh toán
                  </h2>
                  <p className="text-xs text-slate-400 mt-1">
                    Mã giao dịch PaymentGate:{" "}
                    <span className="font-mono text-emerald-400">{payment.buildId}</span>
                  </p>
                </div>
                {remainingSeconds !== null && (
                  <div className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-full bg-amber-500/10 border border-amber-500/30 text-amber-300 text-xs font-semibold">
                    <Clock className="w-3.5 h-3.5" />
                    <span>Giữ vé: {formatCountdown(remainingSeconds)}</span>
                  </div>
                )}
              </div>

              <div className="grid grid-cols-1 md:grid-cols-2 gap-6 items-center">
                {/* VietQR Code */}
                <div className="flex flex-col items-center bg-white rounded-2xl p-4">
                  <img
                    src={payment.qrUrl}
                    alt="VietQR Code"
                    className="w-56 h-56 object-contain rounded-xl"
                  />
                  <p className="text-slate-600 text-xs mt-2 font-medium text-center">
                    Quét mã QR bằng ứng dụng ngân hàng
                  </p>
                </div>

                {/* Bank Info */}
                <div className="space-y-3 text-xs">
                  <div className="p-3 rounded-xl bg-slate-900/80 border border-slate-800 flex items-center justify-between">
                    <span className="text-slate-400">Ngân hàng</span>
                    <span className="font-bold text-emerald-400">{payment.bankId}</span>
                  </div>

                  <div className="p-3 rounded-xl bg-slate-900/80 border border-slate-800 flex items-center justify-between gap-2">
                    <span className="text-slate-400">Số tài khoản</span>
                    <div className="flex items-center gap-2">
                      <span className="font-mono font-bold text-white">
                        {payment.accountNumber}
                      </span>
                      <button
                        type="button"
                        onClick={() => handleCopy("account", payment.accountNumber)}
                        className="p-1 rounded bg-slate-800 hover:bg-slate-700 text-slate-300"
                        title="Sao chép số tài khoản"
                      >
                        {copiedField === "account" ? (
                          <Check className="w-3.5 h-3.5 text-emerald-400" />
                        ) : (
                          <Copy className="w-3.5 h-3.5" />
                        )}
                      </button>
                    </div>
                  </div>

                  <div className="p-3 rounded-xl bg-slate-900/80 border border-slate-800 flex items-center justify-between gap-2">
                    <span className="text-slate-400">Chủ tài khoản</span>
                    <span className="font-semibold text-white text-right">
                      {payment.accountName}
                    </span>
                  </div>

                  <div className="p-3 rounded-xl bg-slate-900/80 border border-slate-800 flex items-center justify-between gap-2">
                    <span className="text-slate-400">Nội dung CK</span>
                    <div className="flex items-center gap-2">
                      <span className="font-mono text-slate-200 truncate max-w-[140px]">
                        Thanh toán {payment.bookingId}
                      </span>
                      <button
                        type="button"
                        onClick={() =>
                          handleCopy("info", `Thanh toán ${payment.bookingId}`)
                        }
                        className="p-1 rounded bg-slate-800 hover:bg-slate-700 text-slate-300"
                        title="Sao chép nội dung"
                      >
                        {copiedField === "info" ? (
                          <Check className="w-3.5 h-3.5 text-emerald-400" />
                        ) : (
                          <Copy className="w-3.5 h-3.5" />
                        )}
                      </button>
                    </div>
                  </div>

                  <div className="p-3 rounded-xl bg-emerald-500/10 border border-emerald-500/20 flex items-center justify-between">
                    <span className="text-slate-300">Số tiền</span>
                    <span className="font-extrabold text-sm text-emerald-400">
                      {payment.amount.toLocaleString("vi-VN")} VNĐ
                    </span>
                  </div>
                </div>
              </div>

              {stage === "pending" ? (
                <button
                  type="button"
                  onClick={handleNotifyPaid}
                  className="w-full py-3.5 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-sm transition-all shadow-lg shadow-emerald-500/20"
                >
                  Tôi đã quét mã và thanh toán xong
                </button>
              ) : (
                <div className="flex items-center justify-center gap-3 py-3.5 rounded-xl bg-amber-500/10 border border-amber-500/30 text-amber-300 text-sm font-medium">
                  <Loader2 className="w-4 h-4 animate-spin" />
                  <span>Đang xác nhận giao dịch từ PaymentGate...</span>
                </div>
              )}
            </div>
          )}
        </div>

        {/* Order Summary */}
        <div className="space-y-4">
          <div className="bg-[#141922] p-6 rounded-2xl border border-slate-800 space-y-4 sticky top-24">
            <h2 className="text-sm font-bold text-white uppercase tracking-wider">
              Tóm tắt đơn hàng
            </h2>
            <div className="space-y-2 text-xs text-slate-300">
              <div className="flex justify-between gap-2">
                <span className="text-slate-400 shrink-0">Sự kiện:</span>
                <span className="font-semibold text-white text-right">
                  {displayEventTitle}
                </span>
              </div>
              {tier ? (
                <>
                  <div className="flex justify-between gap-2">
                    <span className="text-slate-400 shrink-0">Hạng vé:</span>
                    <span className="font-semibold text-white text-right">{tier.name}</span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-slate-400">Số lượng:</span>
                    <span className="font-semibold text-white">{quantity} vé</span>
                  </div>
                </>
              ) : (
                existingOrder?.items.map((item) => (
                  <div key={item.id} className="flex justify-between gap-2">
                    <span className="text-slate-400 shrink-0">
                      {item.ticketTypeName}:
                    </span>
                    <span className="font-semibold text-white text-right">
                      {item.quantity} vé
                    </span>
                  </div>
                ))
              )}
              {(payment?.bookingId || existingOrder?.orderCode) && (
                <div className="flex justify-between gap-2">
                  <span className="text-slate-400 shrink-0">Mã đơn:</span>
                  <span className="font-mono text-emerald-400 truncate">
                    {payment?.bookingId ?? existingOrder?.orderCode}
                  </span>
                </div>
              )}
              <div className="border-t border-slate-800 pt-3 flex justify-between items-center text-sm font-bold">
                <span className="text-white">Tổng cộng:</span>
                <span className="text-emerald-400">
                  {totalPrice === 0
                    ? "Miễn phí"
                    : `${totalPrice.toLocaleString("vi-VN")}đ`}
                </span>
              </div>
            </div>
            <div className="flex items-center gap-1.5 text-[11px] text-slate-500 pt-2 border-t border-slate-800">
              <ShieldCheck className="w-3.5 h-3.5 text-emerald-500 shrink-0" />
              <span>Xác thực HMAC-SHA256 & bảo mật giao dịch</span>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
};
