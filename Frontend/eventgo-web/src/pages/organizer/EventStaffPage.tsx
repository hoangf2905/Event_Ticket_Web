import { useCallback, useEffect, useState, type FormEvent } from "react";
import { Link, useLocation, useParams } from "react-router-dom";
import { ArrowLeft, Loader2, Search, UserMinus, UserPlus, Users } from "lucide-react";
import {
  assignEventStaff,
  getEventStaff,
  lookupEventStaff,
  revokeEventStaff,
} from "../../services/eventStaffService";
import { getCheckInStats } from "../../services/ticketService";
import { formatDateTime } from "../../lib/checkIn";
import type {
  CheckInStatsResponse,
  EventStaffAssignmentResponse,
  StaffLookupResponse,
} from "../../types";

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/**
 * UC20: Ban tổ chức phân công tài khoản Nhân viên check-in (do Admin cấp) cho sự kiện
 * theo email, kèm ghi chú ca/cổng; thu hồi khi cần. Kèm số vé đã check-in (FR47).
 */
export const EventStaffPage = () => {
  const { eventId = "" } = useParams();
  const location = useLocation();
  const eventTitle = (location.state as { title?: string } | null)?.title;

  const [staff, setStaff] = useState<EventStaffAssignmentResponse[]>([]);
  const [stats, setStats] = useState<CheckInStatsResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [email, setEmail] = useState("");
  const [note, setNote] = useState("");
  const [formError, setFormError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [searching, setSearching] = useState(false);
  const [candidate, setCandidate] = useState<StaffLookupResponse | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [revokingId, setRevokingId] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setLoadError(null);
    try {
      setStaff(await getEventStaff(eventId));
    } catch (err: unknown) {
      setLoadError((err as { message?: string })?.message ?? "Không tải được danh sách phân công.");
    } finally {
      setLoading(false);
    }
    getCheckInStats(eventId).then(setStats).catch(() => setStats(null));
  }, [eventId]);

  useEffect(() => {
    void load();
  }, [load]);

  // UC20 bước 3: tìm nhân viên theo email.
  const handleSearch = async (e: FormEvent) => {
    e.preventDefault();
    setFormError(null);
    setMessage(null);
    setCandidate(null);
    const trimmed = email.trim();
    if (!EMAIL_PATTERN.test(trimmed)) {
      setFormError("Nhập email hợp lệ của tài khoản Nhân viên check-in.");
      return;
    }
    setSearching(true);
    try {
      setCandidate(await lookupEventStaff(eventId, trimmed));
    } catch (err: unknown) {
      setFormError((err as { message?: string })?.message ?? "Không tìm được nhân viên.");
    } finally {
      setSearching(false);
    }
  };

  // UC20 bước 4–5: chọn nhân viên, nhập ca/cổng (tùy chọn) và xác nhận.
  const handleAssign = async () => {
    if (!candidate) return;
    setFormError(null);
    setMessage(null);
    setSubmitting(true);
    try {
      const assigned = await assignEventStaff(eventId, candidate.email, note);
      setMessage(`Đã phân công ${assigned.fullName}. Nhân viên sẽ nhận email thông báo.`);
      setEmail("");
      setNote("");
      setCandidate(null);
      await load();
    } catch (err: unknown) {
      setFormError((err as { message?: string })?.message ?? "Không phân công được.");
    } finally {
      setSubmitting(false);
    }
  };

  const handleRevoke = async (assignment: EventStaffAssignmentResponse) => {
    if (!window.confirm(`Thu hồi phân công của ${assignment.fullName}?`)) return;
    setRevokingId(assignment.id);
    setMessage(null);
    setFormError(null);
    try {
      await revokeEventStaff(eventId, assignment.id);
      setMessage(`Đã thu hồi phân công của ${assignment.fullName}.`);
      await load();
    } catch (err: unknown) {
      setFormError((err as { message?: string })?.message ?? "Không thu hồi được.");
    } finally {
      setRevokingId(null);
    }
  };

  const active = staff.filter((x) => x.isActive);
  const revoked = staff.filter((x) => !x.isActive);

  return (
    <div className="space-y-6 max-w-3xl">
      <div>
        <Link to="/organizer/events" className="text-xs text-slate-400 hover:text-white inline-flex items-center gap-1">
          <ArrowLeft className="w-3.5 h-3.5" /> Sự kiện của tôi
        </Link>
        <h1 className="text-2xl font-bold text-white mt-2 flex items-center gap-2">
          <Users className="w-6 h-6 text-emerald-400" />
          Nhân viên check-in
        </h1>
        {eventTitle && <p className="text-sm text-slate-300 mt-1">{eventTitle}</p>}
        <p className="text-xs text-slate-400 mt-1">
          Tài khoản Nhân viên check-in do Admin cấp. Phân công theo email; nhân viên quét vé
          trong khung giờ check-in của sự kiện.
        </p>
      </div>

      {stats && (
        <div className="bg-[#141A1E] border border-slate-800 rounded-2xl p-5 flex items-center justify-between text-sm">
          <span className="text-slate-400">Đã check-in</span>
          <span className="text-white font-bold">
            {stats.checkedIn} / {stats.sold} vé đã bán
          </span>
        </div>
      )}

      <section className="bg-[#141A1E] border border-slate-800 rounded-2xl p-5 space-y-3">
        <h2 className="text-sm font-bold text-white">Thêm nhân viên</h2>
        <form onSubmit={handleSearch} noValidate className="flex flex-col sm:flex-row gap-2">
          <label htmlFor="staff-email" className="sr-only">
            Email tài khoản nhân viên
          </label>
          <input
            id="staff-email"
            type="email"
            value={email}
            maxLength={256}
            onChange={(e) => {
              setEmail(e.target.value);
              setCandidate(null);
            }}
            placeholder="Email tài khoản nhân viên"
            className="flex-1 bg-slate-900 border border-slate-700 rounded-xl px-3.5 py-2 text-xs text-white focus:outline-none focus:border-emerald-500"
          />
          <button
            type="submit"
            disabled={searching}
            className="inline-flex items-center justify-center gap-2 px-4 py-2 rounded-xl bg-slate-800 hover:bg-slate-700 text-slate-200 text-xs font-semibold disabled:opacity-50"
          >
            {searching ? <Loader2 className="w-4 h-4 animate-spin" /> : <Search className="w-4 h-4" />}
            Tìm
          </button>
        </form>

        {candidate && (
          <div className="border border-slate-700 rounded-xl p-4 space-y-3">
            <div>
              <p className="text-sm text-white font-medium">{candidate.fullName}</p>
              <p className="text-xs text-slate-400">{candidate.email}</p>
            </div>
            {candidate.alreadyAssigned ? (
              <p className="text-xs text-amber-400">Nhân viên này đã được phân công cho sự kiện.</p>
            ) : (
              <>
                <div>
                  <label htmlFor="staff-note" className="text-xs text-slate-400 block mb-1">
                    Ca hoặc cổng (không bắt buộc)
                  </label>
                  <input
                    id="staff-note"
                    value={note}
                    maxLength={100}
                    onChange={(e) => setNote(e.target.value)}
                    placeholder="Ca tối, cổng A"
                    className="w-full bg-slate-900 border border-slate-700 rounded-xl px-3.5 py-2 text-xs text-white focus:outline-none focus:border-emerald-500"
                  />
                </div>
                <div className="flex gap-2">
                  <button
                    type="button"
                    onClick={() => void handleAssign()}
                    disabled={submitting}
                    className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold disabled:opacity-50"
                  >
                    {submitting ? <Loader2 className="w-4 h-4 animate-spin" /> : <UserPlus className="w-4 h-4" />}
                    Xác nhận phân công
                  </button>
                  <button
                    type="button"
                    onClick={() => setCandidate(null)}
                    className="px-4 py-2 rounded-xl text-xs text-slate-400 hover:text-white"
                  >
                    Hủy
                  </button>
                </div>
              </>
            )}
          </div>
        )}

        {formError && <p role="alert" className="text-xs text-red-400 whitespace-pre-line">{formError}</p>}
        {message && <p role="status" className="text-xs text-emerald-400">{message}</p>}
      </section>

      <section className="bg-[#141A1E] border border-slate-800 rounded-2xl p-5 space-y-3">
        <h2 className="text-sm font-bold text-white">Đang phân công ({active.length})</h2>
        {loading ? (
          <div className="flex items-center gap-2 text-slate-400 text-xs">
            <Loader2 className="w-4 h-4 animate-spin text-emerald-400" /> Đang tải…
          </div>
        ) : loadError ? (
          <p role="alert" className="text-xs text-red-400">{loadError}</p>
        ) : active.length === 0 ? (
          <p className="text-xs text-slate-400">Chưa phân công nhân viên nào.</p>
        ) : (
          <ul className="divide-y divide-slate-800">
            {active.map((x) => (
              <li key={x.id} className="py-3 flex items-center justify-between gap-3">
                <div className="min-w-0">
                  <p className="text-sm text-white font-medium truncate">{x.fullName}</p>
                  <p className="text-xs text-slate-400 truncate">{x.email}</p>
                  <p className="text-[11px] text-slate-500">
                    Phân công lúc {formatDateTime(x.assignedAt)}
                    {x.note ? ` · ${x.note}` : ""}
                  </p>
                </div>
                <button
                  type="button"
                  onClick={() => void handleRevoke(x)}
                  disabled={revokingId === x.id}
                  className="shrink-0 inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold bg-red-500/10 text-red-400 hover:bg-red-500/20 border border-red-500/20 disabled:opacity-50"
                >
                  {revokingId === x.id ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <UserMinus className="w-3.5 h-3.5" />}
                  Thu hồi
                </button>
              </li>
            ))}
          </ul>
        )}
        {revoked.length > 0 && (
          <details className="text-xs text-slate-400">
            <summary className="cursor-pointer">Đã thu hồi ({revoked.length})</summary>
            <ul className="mt-2 space-y-1">
              {revoked.map((x) => (
                <li key={x.id}>
                  {x.fullName} · {x.email}
                </li>
              ))}
            </ul>
          </details>
        )}
      </section>
    </div>
  );
};
