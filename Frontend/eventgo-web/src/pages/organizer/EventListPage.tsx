import { useState, useEffect } from "react";
import { Link } from "react-router-dom";
import {
  Plus,
  Edit,
  Users,
  Loader2,
  AlertCircle,
  Globe,
  CheckCircle2,
  X,
  Ban,
  PauseCircle,
  PlayCircle,
  Trash2,
} from "lucide-react";
import {
  getMyEvents,
  publishEvent,
  cancelEvent,
  pauseEvent,
  resumeEvent,
  deleteEvent,
} from "../../services/eventService";
import type { ManagedEventResponse } from "../../types";

function formatEventDate(startsAt: string): string {
  const d = new Date(startsAt);
  const hours = d.getHours().toString().padStart(2, "0");
  const minutes = d.getMinutes().toString().padStart(2, "0");
  const day = d.getDate().toString().padStart(2, "0");
  const month = (d.getMonth() + 1).toString().padStart(2, "0");
  const year = d.getFullYear();
  return `${hours}:${minutes} · ${day}.${month}.${year}`;
}

function getStatusLabel(status: string): string {
  const map: Record<string, string> = {
    Draft: "Bản nháp",
    PendingApproval: "Chờ duyệt",
    Approved: "Đã duyệt",
    Published: "Đang mở bán",
    Paused: "Tạm dừng",
    Hidden: "Bị ẩn bởi Admin",
    Rejected: "Bị từ chối",
    Cancelled: "Đã hủy",
    Completed: "Đã kết thúc",
  };
  return map[status] ?? status;
}

// UC16, UC14 3E: hủy được mọi sự kiện chưa kết thúc, chưa hủy.
const CANCELLABLE_STATUSES = new Set([
  "Draft",
  "PendingApproval",
  "Rejected",
  "Approved",
  "Published",
  "Paused",
  "Hidden",
]);

function canCancelEvent(status: string): boolean {
  return CANCELLABLE_STATUSES.has(status);
}

// FR20, UC14 3C: server chỉ cho xóa khi chưa có vé bán (409 kèm hướng dẫn nếu đã có).
// Sự kiện bị Admin ẩn không xóa được (chỉ hủy).
// FR17: các trạng thái BTC được sửa (khớp server).
const EDITABLE_STATUSES = new Set(["Draft", "Rejected", "Published", "Paused"]);

const DELETABLE_STATUSES = new Set([
  "Draft",
  "PendingApproval",
  "Rejected",
  "Approved",
  "Published",
  "Paused",
  "Cancelled",
]);

function getStatusClass(status: string): string {
  if (status === "Published")
    return "bg-emerald-500/10 text-emerald-400 border border-emerald-500/20";
  if (status === "Approved")
    return "bg-blue-500/10 text-blue-400 border border-blue-500/20";
  if (status === "Paused")
    return "bg-sky-500/10 text-sky-400 border border-sky-500/20";
  if (status === "Hidden")
    return "bg-fuchsia-500/10 text-fuchsia-400 border border-fuchsia-500/20";
  if (status === "PendingApproval")
    return "bg-amber-500/10 text-amber-400 border border-amber-500/20";
  if (status === "Rejected" || status === "Cancelled")
    return "bg-red-500/10 text-red-400 border border-red-500/20";
  return "bg-slate-800 text-slate-400";
}

function CancelEventModal({
  event,
  submitting,
  error,
  onConfirm,
  onClose,
}: {
  event: ManagedEventResponse;
  submitting: boolean;
  error: string | null;
  onConfirm: (reason: string) => void;
  onClose: () => void;
}) {
  const [reason, setReason] = useState("");

  return (
    <div className="fixed inset-0 z-50 bg-black/70 backdrop-blur-sm flex items-center justify-center p-4">
      <div className="bg-[#151c24] border border-red-900/50 rounded-2xl max-w-md w-full p-6 space-y-4 shadow-2xl">
        <div className="flex items-start justify-between gap-3">
          <div>
            <h2 className="text-base font-bold text-white">Hủy sự kiện</h2>
            <p className="text-xs text-slate-400 mt-1">
              Bạn sắp hủy sự kiện{" "}
              <span className="text-white font-semibold">"{event.title}"</span>.
              Hành động này không thể hoàn tác.
            </p>
          </div>
          <button
            type="button"
            onClick={onClose}
            disabled={submitting}
            className="p-1 text-slate-400 hover:text-white transition-colors disabled:opacity-50"
            title="Đóng"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        <div className="space-y-1.5">
          <label
            htmlFor="cancel-event-reason"
            className="block text-xs font-medium text-slate-300"
          >
            Lý do hủy sự kiện
          </label>
          <textarea
            id="cancel-event-reason"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            placeholder="Nhập lý do hủy sự kiện (không bắt buộc)…"
            rows={4}
            maxLength={2000}
            disabled={submitting}
            className="w-full bg-slate-900 border border-slate-700 rounded-xl px-3 py-2 text-xs text-white resize-none focus:outline-none focus:border-red-500 disabled:opacity-50"
          />
          <p className="text-[11px] text-slate-500 text-right">
            {reason.length}/2000
          </p>
        </div>

        {error && (
          <div className="flex items-start gap-2 p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-xs text-red-400">
            <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
            <span>{error}</span>
          </div>
        )}

        <div className="flex gap-2 justify-end pt-1">
          <button
            type="button"
            onClick={onClose}
            disabled={submitting}
            className="px-4 py-2 text-xs rounded-lg bg-slate-800 hover:bg-slate-700 text-white transition-colors disabled:opacity-50"
          >
            Đóng
          </button>
          <button
            type="button"
            disabled={submitting}
            onClick={() => onConfirm(reason)}
            className="inline-flex items-center gap-1.5 px-4 py-2 text-xs rounded-lg bg-red-500/20 hover:bg-red-500/30 text-red-400 border border-red-500/30 font-semibold transition-colors disabled:opacity-50"
          >
            {submitting ? (
              <Loader2 className="w-3.5 h-3.5 animate-spin" />
            ) : (
              <Ban className="w-3.5 h-3.5" />
            )}
            <span>{submitting ? "Đang hủy…" : "Xác nhận hủy"}</span>
          </button>
        </div>
      </div>
    </div>
  );
}

export const EventListPage = () => {
  const [events, setEvents] = useState<ManagedEventResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [publishingId, setPublishingId] = useState<string | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [cancelTarget, setCancelTarget] = useState<ManagedEventResponse | null>(
    null,
  );
  const [cancellingId, setCancellingId] = useState<string | null>(null);
  const [cancelError, setCancelError] = useState<string | null>(null);
  const [actionMessage, setActionMessage] = useState<{
    type: "success" | "error";
    text: string;
  } | null>(null);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    getMyEvents()
      .then((data) => {
        if (cancelled) return;
        setEvents(data);
        setError(null);
      })
      .catch((err) => {
        if (cancelled) return;
        setError(err?.message ?? "Không thể tải danh sách sự kiện.");
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, []);

  const handlePublish = async (ev: ManagedEventResponse) => {
    const confirmed = window.confirm(
      `Bạn có chắc chắn muốn công khai sự kiện "${ev.title}" lên trang chủ không? Sau khi công khai, khách hàng có thể xem và đặt vé.`
    );
    if (!confirmed) return;

    setPublishingId(ev.id);
    setActionMessage(null);
    try {
      const updated = await publishEvent(ev.id);
      setEvents((prev) =>
        prev.map((item) =>
          item.id === ev.id ? { ...item, status: updated.status } : item
        )
      );
      setActionMessage({
        type: "success",
        text: `Đã công khai sự kiện "${ev.title}" thành công! Sự kiện hiện đã có mặt trên trang chủ.`,
      });
    } catch (err: unknown) {
      const msg =
        (err as { message?: string })?.message ?? "Không thể công khai sự kiện.";
      setActionMessage({
        type: "error",
        text: msg,
      });
    } finally {
      setPublishingId(null);
    }
  };

  const runAction = async (
    ev: ManagedEventResponse,
    confirmText: string,
    action: () => Promise<ManagedEventResponse | void>,
    successText: string,
  ) => {
    if (!window.confirm(confirmText)) return;
    setBusyId(ev.id);
    setActionMessage(null);
    try {
      const updated = await action();
      setEvents((prev) =>
        updated
          ? prev.map((item) => (item.id === ev.id ? updated : item))
          : prev.filter((item) => item.id !== ev.id),
      );
      setActionMessage({ type: "success", text: successText });
    } catch (err: unknown) {
      setActionMessage({
        type: "error",
        text:
          (err as { message?: string })?.message ?? "Không thể thực hiện thao tác.",
      });
    } finally {
      setBusyId(null);
    }
  };

  const handlePause = (ev: ManagedEventResponse) =>
    runAction(
      ev,
      `Tạm dừng bán vé sự kiện "${ev.title}"? Sự kiện sẽ ẩn khỏi trang chủ và khách không đặt vé được cho tới khi bạn mở bán lại. Vé đã bán vẫn dùng được.`,
      () => pauseEvent(ev.id),
      `Đã tạm dừng bán vé sự kiện "${ev.title}".`,
    );

  const handleResume = (ev: ManagedEventResponse) =>
    runAction(
      ev,
      `Mở bán lại sự kiện "${ev.title}"? Sự kiện sẽ hiện lại trên trang chủ.`,
      () => resumeEvent(ev.id),
      `Đã mở bán lại sự kiện "${ev.title}".`,
    );

  const handleDelete = (ev: ManagedEventResponse) =>
    runAction(
      ev,
      `Xóa hẳn sự kiện "${ev.title}"? Chỉ xóa được khi chưa có vé bán; nếu đã có vé, hãy dùng Hủy sự kiện. Hành động này không thể hoàn tác.`,
      () => deleteEvent(ev.id),
      `Đã xóa sự kiện "${ev.title}".`,
    );

  const openCancelModal = (ev: ManagedEventResponse) => {
    setCancelError(null);
    setCancelTarget(ev);
  };

  const closeCancelModal = () => {
    if (cancellingId) return;
    setCancelError(null);
    setCancelTarget(null);
  };

  const handleCancelConfirm = async (reason: string) => {
    if (!cancelTarget) return;
    const target = cancelTarget;
    setCancellingId(target.id);
    setCancelError(null);
    setActionMessage(null);
    try {
      const updated = await cancelEvent(target.id, reason);
      setEvents((prev) =>
        prev.map((item) => (item.id === target.id ? updated : item)),
      );
      setCancelTarget(null);
      setActionMessage({
        type: "success",
        text: `Đã hủy sự kiện "${target.title}" thành công.`,
      });
    } catch (err: unknown) {
      const msg =
        (err as { message?: string })?.message ?? "Không thể hủy sự kiện.";
      setCancelError(msg);
    } finally {
      setCancellingId(null);
    }
  };

  return (
    <div className="space-y-6">
      <div className="flex justify-between items-center">
        <div>
          <h1 className="text-2xl font-bold text-white">Danh sách sự kiện</h1>
          <p className="text-xs text-slate-400 mt-1">
            Quản lý các sự kiện bạn đã tạo và cấu hình
          </p>
        </div>
        <Link
          to="/organizer/create-event"
          className="inline-flex items-center gap-2 px-3.5 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors"
        >
          <Plus className="w-4 h-4" />
          <span>Tạo sự kiện mới</span>
        </Link>
      </div>

      {actionMessage && (
        <div
          className={`flex items-center justify-between p-4 rounded-xl text-xs ${
            actionMessage.type === "success"
              ? "bg-emerald-500/10 text-emerald-400 border border-emerald-500/20"
              : "bg-red-500/10 text-red-400 border border-red-500/20"
          }`}
        >
          <div className="flex items-center gap-2">
            {actionMessage.type === "success" ? (
              <CheckCircle2 className="w-4 h-4 shrink-0" />
            ) : (
              <AlertCircle className="w-4 h-4 shrink-0" />
            )}
            <span>{actionMessage.text}</span>
          </div>
          <button
            onClick={() => setActionMessage(null)}
            className="p-1 hover:opacity-75 transition-opacity"
            title="Đóng"
          >
            <X className="w-4 h-4" />
          </button>
        </div>
      )}

      {loading && (
        <div className="flex items-center justify-center py-12 gap-3 text-slate-400">
          <Loader2 className="w-5 h-5 animate-spin text-emerald-400" />
          <span className="text-sm">Đang tải…</span>
        </div>
      )}

      {error && !loading && (
        <div className="flex items-center justify-center py-12 gap-3 text-red-400">
          <AlertCircle className="w-5 h-5" />
          <span className="text-sm">{error}</span>
        </div>
      )}

      {!loading && !error && (
        <div className="bg-[#141A1E] border border-slate-800 rounded-2xl overflow-hidden">
          {events.length === 0 ? (
            <div className="p-12 text-center text-slate-500 text-xs">
              Bạn chưa tạo sự kiện nào.
              <br />
              <Link
                to="/organizer/create-event"
                className="text-emerald-400 underline mt-2 inline-block"
              >
                Tạo sự kiện đầu tiên →
              </Link>
            </div>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-left text-xs">
                <thead>
                  <tr className="border-b border-slate-800 text-slate-400 bg-slate-900/40">
                    <th className="py-3.5 px-4 font-semibold">Tên sự kiện</th>
                    <th className="py-3.5 px-4 font-semibold">Thời gian</th>
                    <th className="py-3.5 px-4 font-semibold">Địa điểm</th>
                    <th className="py-3.5 px-4 font-semibold">Tổ chức</th>
                    <th className="py-3.5 px-4 font-semibold">Trạng thái</th>
                    <th className="py-3.5 px-4 font-semibold text-right">
                      Thao tác
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-800/60 text-slate-300">
                  {events.map((ev) => (
                    <tr key={ev.id} className="hover:bg-slate-800/20">
                      <td className="py-3.5 px-4 font-bold text-white">
                        {ev.title}
                      </td>
                      <td className="py-3.5 px-4">
                        {formatEventDate(ev.startsAt)}
                      </td>
                      <td className="py-3.5 px-4">
                        {ev.venueName}, {ev.city}
                      </td>
                      <td className="py-3.5 px-4 text-slate-400">
                        {ev.organizationName}
                      </td>
                      <td className="py-3.5 px-4">
                        <span
                          className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${getStatusClass(ev.status)}`}
                        >
                          {getStatusLabel(ev.status)}
                        </span>
                        {ev.lastReviewNote && ev.status === "Rejected" && (
                          <p className="text-[10px] text-red-400 mt-1 max-w-[200px] truncate" title={ev.lastReviewNote}>
                            {ev.lastReviewNote}
                          </p>
                        )}
                      </td>
                      <td className="py-3.5 px-4 text-right">
                        <div className="inline-flex items-center justify-end gap-2">
                          {ev.status === "Approved" && (
                            <button
                              type="button"
                              onClick={() => handlePublish(ev)}
                              disabled={publishingId === ev.id}
                              className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-xs transition-colors shadow-sm disabled:opacity-50"
                              title="Công khai sự kiện lên trang chủ"
                            >
                              {publishingId === ev.id ? (
                                <Loader2 className="w-3.5 h-3.5 animate-spin" />
                              ) : (
                                <Globe className="w-3.5 h-3.5" />
                              )}
                              <span>Công khai</span>
                            </button>
                          )}
                          {/* UC20: phân công Nhân viên check-in cho sự kiện đã duyệt; vé đã bán vẫn
                              check-in được khi sự kiện tạm dừng, bị ẩn hay chờ duyệt lại (UC21, BR02). */}
                          {ev.publishedAt &&
                            ev.status !== "Cancelled" &&
                            ev.status !== "Completed" && (
                            <Link
                              to={`/organizer/events/${ev.id}/staff`}
                              state={{ title: ev.title }}
                              className="p-1.5 inline-block text-slate-400 hover:text-emerald-400 rounded hover:bg-slate-800"
                              title="Nhân viên check-in"
                            >
                              <Users className="w-4 h-4" />
                            </Link>
                          )}
                          {EDITABLE_STATUSES.has(ev.status) && (
                            <Link
                              to={`/organizer/create-event?editId=${ev.id}`}
                              className="p-1.5 inline-block text-slate-400 hover:text-white rounded hover:bg-slate-800"
                              title="Chỉnh sửa"
                            >
                              <Edit className="w-4 h-4" />
                            </Link>
                          )}
                          {ev.status === "Published" && (
                            <button
                              type="button"
                              onClick={() => handlePause(ev)}
                              disabled={busyId === ev.id}
                              className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg bg-sky-500/10 hover:bg-sky-500/20 text-sky-400 border border-sky-500/20 text-xs font-semibold transition-colors disabled:opacity-50"
                              title="Tạm dừng bán vé"
                            >
                              <PauseCircle className="w-3.5 h-3.5" />
                              <span>Tạm dừng</span>
                            </button>
                          )}
                          {ev.status === "Paused" && (
                            <button
                              type="button"
                              onClick={() => handleResume(ev)}
                              disabled={busyId === ev.id}
                              className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg bg-emerald-500/10 hover:bg-emerald-500/20 text-emerald-400 border border-emerald-500/20 text-xs font-semibold transition-colors disabled:opacity-50"
                              title="Tiếp tục bán vé"
                            >
                              <PlayCircle className="w-3.5 h-3.5" />
                              <span>Mở bán lại</span>
                            </button>
                          )}
                          {DELETABLE_STATUSES.has(ev.status) && (
                            <button
                              type="button"
                              onClick={() => handleDelete(ev)}
                              disabled={busyId === ev.id}
                              className="p-1.5 inline-block text-slate-400 hover:text-red-400 rounded hover:bg-slate-800 disabled:opacity-50"
                              title="Xóa sự kiện (chỉ khi chưa có vé bán)"
                            >
                              <Trash2 className="w-4 h-4" />
                            </button>
                          )}
                          {canCancelEvent(ev.status) && (
                            <button
                              type="button"
                              onClick={() => openCancelModal(ev)}
                              disabled={cancellingId === ev.id}
                              className="inline-flex items-center gap-1.5 px-2.5 py-1.5 rounded-lg bg-red-500/10 hover:bg-red-500/20 text-red-400 border border-red-500/20 text-xs font-semibold transition-colors disabled:opacity-50"
                              title="Hủy sự kiện"
                            >
                              <Ban className="w-3.5 h-3.5" />
                              <span>Hủy sự kiện</span>
                            </button>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}

      {cancelTarget && (
        <CancelEventModal
          event={cancelTarget}
          submitting={cancellingId === cancelTarget.id}
          error={cancelError}
          onConfirm={handleCancelConfirm}
          onClose={closeCancelModal}
        />
      )}
    </div>
  );
};
