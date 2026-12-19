import { useState, useEffect } from "react";
import { useParams, useNavigate, useLocation } from "react-router-dom";
import { toast } from "sonner";
import {
  Calendar,
  MapPin,
  Ticket,
  ShieldCheck,
  ChevronRight,
  Loader2,
  AlertCircle,
  Clock,
  Heart,
} from "lucide-react";
import {
  getPublishedEventById,
  getSavedEvents,
  saveEvent,
  unsaveEvent,
} from "../../services/eventService";
import { resolveMediaUrl } from "../../services/api";
import type { EventResponse, TicketTypeResponse } from "../../types";
import { useAuthStore } from "../../stores/useAuthStore";

function formatEventDate(startsAt: string): string {
  const d = new Date(startsAt);
  const weekdays = ["Chủ nhật", "Thứ 2", "Thứ 3", "Thứ 4", "Thứ 5", "Thứ 6", "Thứ 7"];
  const hours = d.getHours().toString().padStart(2, "0");
  const minutes = d.getMinutes().toString().padStart(2, "0");
  const day = d.getDate().toString().padStart(2, "0");
  const month = (d.getMonth() + 1).toString().padStart(2, "0");
  const year = d.getFullYear();
  return `${hours}:${minutes} · ${weekdays[d.getDay()]}, ${day}.${month}.${year}`;
}

export const EventDetailPage = () => {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const location = useLocation();
  const { isAuthenticated } = useAuthStore();
  const [event, setEvent] = useState<EventResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedTier, setSelectedTier] = useState<string>("");
  const [quantity, setQuantity] = useState<number>(1);
  const [isSaved, setIsSaved] = useState(false);
  const [savingWishlist, setSavingWishlist] = useState(false);
  const [lightboxImage, setLightboxImage] = useState<{
    url: string;
    caption: string;
  } | null>(null);

  useEffect(() => {
    if (!id) return;
    let cancelled = false;
    setLoading(true);
    setError(null);
    getPublishedEventById(id)
      .then((data) => {
        if (cancelled) return;
        setEvent(data);
        if (data.ticketTypes.length > 0) {
          const nowMs = Date.now();
          const firstOpenTier = data.ticketTypes.find(
            (t) =>
              t.availableQuantity > 0 &&
              new Date(t.saleEndsAt).getTime() > nowMs,
          );
          setSelectedTier(firstOpenTier?.id ?? data.ticketTypes[0].id);
        }
      })
      .catch((err) => {
        if (cancelled) return;
        setError(err?.message ?? "Không thể tải thông tin sự kiện.");
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [id]);

  useEffect(() => {
    if (!isAuthenticated || !id) {
      setIsSaved(false);
      return;
    }
    let cancelled = false;
    getSavedEvents()
      .then((saved) => {
        if (!cancelled) {
          setIsSaved(saved.some((item) => item.id === id));
        }
      })
      .catch(() => {
        // Keep current saved state on failure
      });
    return () => {
      cancelled = true;
    };
  }, [isAuthenticated, id]);

  const handleToggleSave = async () => {
    if (!event) return;
    if (!isAuthenticated) {
      toast.info("Vui lòng đăng nhập để lưu sự kiện yêu thích.");
      navigate("/login", { state: { from: location } });
      return;
    }
    if (savingWishlist) return;
    setSavingWishlist(true);
    const nextSaved = !isSaved;
    setIsSaved(nextSaved);
    try {
      if (nextSaved) {
        await saveEvent(event.id);
        toast.success("Đã lưu sự kiện vào mục yêu thích.");
      } else {
        await unsaveEvent(event.id);
        toast.success("Đã bỏ lưu sự kiện.");
      }
    } catch (err: unknown) {
      setIsSaved(!nextSaved);
      toast.error(
        (err as { message?: string })?.message ??
          "Không thể cập nhật danh sách yêu thích.",
      );
    } finally {
      setSavingWishlist(false);
    }
  };

  if (loading) {
    return (
      <div className="max-w-6xl mx-auto px-4 py-16 flex flex-col items-center justify-center gap-4">
        <Loader2 className="w-8 h-8 text-emerald-400 animate-spin" />
        <p className="text-slate-400 text-sm">Đang tải thông tin sự kiện…</p>
      </div>
    );
  }

  if (error || !event) {
    return (
      <div className="max-w-6xl mx-auto px-4 py-16 flex flex-col items-center justify-center gap-4">
        <AlertCircle className="w-8 h-8 text-red-400" />
        <p className="text-red-400 text-sm">{error ?? "Không tìm thấy sự kiện."}</p>
        <button
          onClick={() => navigate(-1)}
          className="text-xs text-emerald-400 underline"
        >
          ← Quay lại
        </button>
      </div>
    );
  }

  const now = Date.now();
  const isEnded = new Date(event.endsAt).getTime() <= now;
  const currentTier: TicketTypeResponse | undefined = event.ticketTypes.find(
    (t) => t.id === selectedTier,
  );
  const isSaleClosed = currentTier
    ? new Date(currentTier.saleEndsAt).getTime() <= now
    : false;
  const canCheckout =
    !isEnded &&
    !isSaleClosed &&
    Boolean(currentTier && currentTier.availableQuantity > 0);
  const totalPrice = currentTier ? currentTier.price * quantity : 0;
  const maxQty = currentTier
    ? Math.min(currentTier.maxQuantityPerOrder, currentTier.availableQuantity)
    : 10;

  return (
    <div className="max-w-6xl mx-auto px-4 py-8">
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-8">
        {/* Left: Event info */}
        <div className="lg:col-span-2 space-y-6">
          {/* Banner */}
          <div className="aspect-video w-full rounded-2xl bg-gradient-to-tr from-slate-900 to-emerald-950/40 border border-slate-800 flex items-center justify-center p-8 relative overflow-hidden">
            <button
              type="button"
              onClick={handleToggleSave}
              disabled={savingWishlist}
              aria-pressed={isSaved}
              aria-label={isSaved ? "Bỏ lưu sự kiện" : "Lưu sự kiện"}
              className={`absolute top-4 right-4 z-20 inline-flex items-center gap-1.5 px-3 py-1.5 rounded-full text-xs font-semibold backdrop-blur-md border transition-all disabled:opacity-60 ${
                isSaved
                  ? "bg-rose-500/90 text-white border-rose-400 shadow-lg shadow-rose-500/30 hover:bg-rose-500"
                  : "bg-slate-950/60 text-slate-200 border-slate-700/80 hover:border-rose-400/60 hover:text-rose-300"
              }`}
            >
              <Heart className={`w-3.5 h-3.5 ${isSaved ? "fill-current" : ""}`} />
              <span>{isSaved ? "Đã lưu" : "Lưu sự kiện"}</span>
            </button>
            {event.coverImageUrl && (
              <img
                src={resolveMediaUrl(event.coverImageUrl)}
                alt={event.title}
                className="absolute inset-0 w-full h-full object-cover"
              />
            )}
            <div
              className={`absolute inset-0 ${
                event.coverImageUrl
                  ? "bg-gradient-to-t from-slate-950/90 via-slate-950/60 to-slate-950/40"
                  : "bg-[radial-gradient(circle_at_bottom_left,_var(--tw-gradient-stops))] from-emerald-500/20 via-transparent to-transparent"
              }`}
            />
            <div className="text-center relative z-10">
              <div className="inline-flex flex-wrap items-center justify-center gap-2">
                <span className="text-xs uppercase tracking-widest text-emerald-400 font-bold px-3 py-1 bg-emerald-500/10 rounded-full border border-emerald-500/20">
                  {event.categoryName}
                </span>
                {isEnded && (
                  <span className="inline-flex items-center gap-1.5 text-xs uppercase tracking-wider text-red-300 font-bold px-3 py-1 bg-red-500/20 rounded-full border border-red-500/40 backdrop-blur-sm">
                    <Clock className="w-3.5 h-3.5" />
                    Sự kiện đã kết thúc
                  </span>
                )}
              </div>
              <h1 className="text-3xl font-extrabold text-white mt-4">
                {event.title}
              </h1>
              <p className="text-slate-300 text-sm mt-2">
                {event.organizationName}
              </p>
            </div>
          </div>

          {/* Event Info */}
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4 bg-[#141922] p-5 rounded-xl border border-slate-800">
            <div className="flex items-center gap-3">
              <div className="w-10 h-10 rounded-lg bg-slate-800 flex items-center justify-center text-emerald-400">
                <Calendar className="w-5 h-5" />
              </div>
              <div>
                <p className="text-xs text-slate-400">Thời gian</p>
                <p className="text-sm font-semibold text-white">
                  {formatEventDate(event.startsAt)}
                </p>
              </div>
            </div>
            <div className="flex items-center gap-3">
              <div className="w-10 h-10 rounded-lg bg-slate-800 flex items-center justify-center text-emerald-400">
                <MapPin className="w-5 h-5" />
              </div>
              <div>
                <p className="text-xs text-slate-400">Địa điểm</p>
                <p className="text-sm font-semibold text-white">
                  {event.venueName}, {event.city}
                </p>
                <p className="text-xs text-slate-500">{event.address}</p>
              </div>
            </div>
          </div>

          {/* Description */}
          <div className="space-y-4 bg-[#141922] p-6 rounded-xl border border-slate-800 text-sm text-slate-300 leading-relaxed">
            <h2 className="text-base font-bold text-white">Giới thiệu sự kiện</h2>
            <p style={{ whiteSpace: "pre-line" }}>{event.description}</p>

            {event.detailImages && event.detailImages.length > 0 && (
              <div className="pt-4 border-t border-slate-800 space-y-3">
                <h3 className="text-sm font-bold text-white">
                  Hình ảnh chi tiết & Bố trí chỗ ngồi
                </h3>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                  {event.detailImages.map((img) => {
                    const imgUrl = resolveMediaUrl(img.url);
                    if (!imgUrl) return null;
                    return (
                      <button
                        key={img.id}
                        type="button"
                        onClick={() =>
                          setLightboxImage({
                            url: imgUrl,
                            caption: img.caption || event.title,
                          })
                        }
                        className="group text-left rounded-xl overflow-hidden border border-slate-800 bg-slate-900/70 hover:border-emerald-500/50 transition-colors"
                      >
                        <div className="aspect-video w-full overflow-hidden bg-slate-950">
                          <img
                            src={imgUrl}
                            alt={img.caption || event.title}
                            className="w-full h-full object-cover group-hover:scale-105 transition-transform duration-300"
                          />
                        </div>
                        {img.caption && (
                          <p className="px-3 py-2 text-xs text-slate-300">
                            {img.caption}
                          </p>
                        )}
                      </button>
                    );
                  })}
                </div>
              </div>
            )}
          </div>
        </div>

        {lightboxImage && (
          <div
            className="fixed inset-0 z-50 bg-black/80 backdrop-blur-sm flex items-center justify-center p-4"
            onClick={() => setLightboxImage(null)}
          >
            <div
              className="max-w-4xl w-full bg-slate-950 border border-slate-800 rounded-2xl overflow-hidden"
              onClick={(e) => e.stopPropagation()}
            >
              <img
                src={lightboxImage.url}
                alt={lightboxImage.caption}
                className="w-full max-h-[80vh] object-contain bg-black"
              />
              <div className="flex items-center justify-between px-4 py-3 border-t border-slate-800">
                <p className="text-xs text-slate-300">{lightboxImage.caption}</p>
                <button
                  type="button"
                  onClick={() => setLightboxImage(null)}
                  className="px-3 py-1 rounded-lg bg-slate-800 hover:bg-slate-700 text-xs text-white"
                >
                  Đóng
                </button>
              </div>
            </div>
          </div>
        )}

        {/* Right: Ticket Selector */}
        <div className="space-y-5">
          <div className="bg-[#141922] border border-slate-800 rounded-2xl p-6 sticky top-24">
            <h2 className="text-lg font-bold text-white mb-4 flex items-center gap-2">
              <Ticket className="w-5 h-5 text-emerald-400" />
              Chọn loại vé
            </h2>

            {event.ticketTypes.length === 0 ? (
              <p className="text-sm text-slate-400">Chưa có loại vé nào.</p>
            ) : (
              <>
                {isEnded && (
                  <div className="mb-4 p-3 rounded-xl bg-red-500/10 border border-red-500/25 text-red-300 text-xs flex items-center gap-2">
                    <Clock className="w-4 h-4 shrink-0" />
                    <span>Sự kiện đã kết thúc và ngừng nhận đặt vé.</span>
                  </div>
                )}

                <div className="space-y-3 mb-6">
                  {event.ticketTypes.map((tier) => {
                    const tierSaleClosed =
                      new Date(tier.saleEndsAt).getTime() <= now;
                    const tierUnavailable =
                      isEnded || tierSaleClosed || tier.availableQuantity === 0;
                    const tierStatusText = isEnded
                      ? "Sự kiện đã kết thúc"
                      : tierSaleClosed
                        ? "Đã đóng bán"
                        : tier.availableQuantity > 0
                          ? `Còn ${tier.availableQuantity} vé`
                          : "Hết vé";

                    return (
                      <div
                        key={tier.id}
                        onClick={() =>
                          !tierUnavailable && setSelectedTier(tier.id)
                        }
                        className={`p-3.5 rounded-xl border transition-all ${
                          tierUnavailable
                            ? "opacity-50 cursor-not-allowed border-slate-800 bg-slate-900/40"
                            : selectedTier === tier.id
                              ? "border-emerald-500 bg-emerald-500/10 cursor-pointer"
                              : "border-slate-800 bg-slate-900/60 hover:border-slate-700 cursor-pointer"
                        }`}
                      >
                        <div className="flex justify-between items-center mb-1">
                          <span className="font-semibold text-sm text-white">
                            {tier.name}
                          </span>
                          <span className="text-emerald-400 font-bold text-sm">
                            {tier.price === 0
                              ? "Miễn phí"
                              : `${tier.price.toLocaleString("vi-VN")}đ`}
                          </span>
                        </div>
                        {tier.description && (
                          <p className="text-xs text-slate-400">
                            {tier.description}
                          </p>
                        )}
                        <p className="text-xs text-slate-500 mt-1">
                          {tierStatusText}
                        </p>
                      </div>
                    );
                  })}
                </div>

                {/* Quantity */}
                <div className="flex justify-between items-center py-3 border-y border-slate-800 mb-6">
                  <span className="text-sm text-slate-300 font-medium">Số lượng vé</span>
                  <div className="flex items-center gap-3">
                    <button
                      disabled={!canCheckout}
                      onClick={() => setQuantity(Math.max(1, quantity - 1))}
                      className="w-8 h-8 rounded-lg bg-slate-800 hover:bg-slate-700 disabled:opacity-50 disabled:cursor-not-allowed text-white font-bold flex items-center justify-center"
                    >
                      -
                    </button>
                    <span className="font-bold text-sm w-4 text-center">
                      {quantity}
                    </span>
                    <button
                      disabled={!canCheckout}
                      onClick={() =>
                        setQuantity(Math.min(maxQty || 10, quantity + 1))
                      }
                      className="w-8 h-8 rounded-lg bg-slate-800 hover:bg-slate-700 disabled:opacity-50 disabled:cursor-not-allowed text-white font-bold flex items-center justify-center"
                    >
                      +
                    </button>
                  </div>
                </div>

                {/* Total & CTA */}
                <div className="space-y-4">
                  <div className="flex justify-between items-center">
                    <span className="text-xs text-slate-400">Tổng thanh toán:</span>
                    <span className="text-xl font-extrabold text-emerald-400">
                      {totalPrice === 0
                        ? "Miễn phí"
                        : `${totalPrice.toLocaleString("vi-VN")}đ`}
                    </span>
                  </div>

                  <button
                    disabled={!canCheckout}
                    onClick={() => {
                      if (!canCheckout || !currentTier) return;
                      if (!isAuthenticated) {
                        navigate("/login", { state: { from: location } });
                        return;
                      }
                      navigate("/checkout", {
                        state: { event, tier: currentTier, quantity, totalPrice },
                      });
                    }}
                    className="w-full py-3 rounded-xl bg-emerald-500 hover:bg-emerald-400 disabled:opacity-50 disabled:cursor-not-allowed text-slate-950 font-bold text-sm flex items-center justify-center gap-2 transition-all shadow-lg shadow-emerald-500/20"
                  >
                    <span>
                      {isEnded
                        ? "Sự kiện đã kết thúc"
                        : isSaleClosed
                          ? "Đã hết hạn mở bán vé"
                          : "Tiến hành đặt vé"}
                    </span>
                    {canCheckout && <ChevronRight className="w-4 h-4" />}
                  </button>

                  <div className="flex items-center justify-center gap-1.5 text-[11px] text-slate-500">
                    <ShieldCheck className="w-3.5 h-3.5 text-emerald-500" />
                    <span>Vé chính hãng, hoàn hủy minh bạch theo quy định BTC</span>
                  </div>
                </div>
              </>
            )}
          </div>
        </div>
      </div>
    </div>
  );
};
