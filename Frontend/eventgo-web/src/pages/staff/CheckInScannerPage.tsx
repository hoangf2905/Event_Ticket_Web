import { useCallback, useEffect, useRef, useState } from "react";
import { Html5Qrcode } from "html5-qrcode";
import {
  AlertTriangle,
  Camera,
  CameraOff,
  CheckCircle2,
  ChevronDown,
  Clock,
  Loader2,
  RefreshCw,
  ScanLine,
  WifiOff,
  XCircle,
} from "lucide-react";
import { ApiError } from "../../services/api";
import {
  checkInTicket,
  getCheckInStats,
  getMyCheckInEvents,
  validateTicket,
} from "../../services/ticketService";
import {
  formatDateTime,
  outcomeFromError,
  outcomeFromSuccess,
  ticketInputFromText,
  type CheckInErrorBody,
  type ScanOutcome,
  type ScanTone,
  type TicketInput,
} from "../../lib/checkIn";
import type { CheckInEventResponse, CheckInStatsResponse } from "../../types";

const CAMERA_ELEMENT_ID = "check-in-camera";
// Camera đọc lại cùng một mã nhiều lần mỗi giây: bỏ qua mã vừa quét trong khoảng này.
const SAME_CODE_COOLDOWN_MS = 3000;

const TONE_STYLES: Record<ScanTone, string> = {
  success: "bg-emerald-500/10 border-emerald-500/40 text-emerald-300",
  used: "bg-amber-500/10 border-amber-500/40 text-amber-300",
  invalid: "bg-red-500/10 border-red-500/40 text-red-300",
  "wrong-event": "bg-red-500/10 border-red-500/40 text-red-300",
  "outside-window": "bg-amber-500/10 border-amber-500/40 text-amber-300",
  "not-assigned": "bg-red-500/10 border-red-500/40 text-red-300",
  network: "bg-slate-500/10 border-slate-500/40 text-slate-200",
};

function ToneIcon({ tone }: { tone: ScanTone }) {
  const className = "w-8 h-8 shrink-0";
  switch (tone) {
    case "success":
      return <CheckCircle2 className={className} />;
    case "used":
    case "outside-window":
      return <AlertTriangle className={className} />;
    case "network":
      return <WifiOff className={className} />;
    default:
      return <XCircle className={className} />;
  }
}

/** Camera sau của thiết bị, đọc QR liên tục khi bật (FR43). Cần HTTPS hoặc localhost. */
function QrCamera({
  onDecoded,
  onError,
}: {
  onDecoded: (text: string) => void;
  onError: (message: string) => void;
}) {
  const onDecodedRef = useRef(onDecoded);
  const onErrorRef = useRef(onError);
  onDecodedRef.current = onDecoded;
  onErrorRef.current = onError;

  useEffect(() => {
    const scanner = new Html5Qrcode(CAMERA_ELEMENT_ID);
    let stopped = false;
    const started = scanner
      .start(
        { facingMode: "environment" },
        { fps: 10, qrbox: { width: 240, height: 240 } },
        (text) => onDecodedRef.current(text),
        () => {
          /* khung hình chưa có QR: bỏ qua */
        },
      )
      .catch((err: unknown) => {
        if (!stopped) {
          onErrorRef.current(
            err instanceof Error && err.message
              ? `Không mở được camera: ${err.message}`
              : "Không mở được camera. Kiểm tra quyền truy cập camera của trình duyệt.",
          );
        }
      });

    return () => {
      stopped = true;
      void started.then(async () => {
        if (scanner.isScanning) {
          await scanner.stop().catch(() => undefined);
        }
        scanner.clear();
      });
    };
  }, []);

  return <div id={CAMERA_ELEMENT_ID} className="w-full max-w-sm mx-auto rounded-xl overflow-hidden bg-black" />;
}

/**
 * UC21: Nhân viên check-in chọn sự kiện được phân công, quét QR bằng camera hoặc
 * nhập mã vé, xem kết quả và số vé đã check-in so với đã bán (FR43–FR47).
 */
export const CheckInScannerPage = () => {
  const [events, setEvents] = useState<CheckInEventResponse[]>([]);
  const [loadingEvents, setLoadingEvents] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [selectedEventId, setSelectedEventId] = useState("");
  const [gateName, setGateName] = useState("");
  const [manualInput, setManualInput] = useState("");
  const [processing, setProcessing] = useState(false);
  const [outcome, setOutcome] = useState<ScanOutcome | null>(null);
  const [stats, setStats] = useState<CheckInStatsResponse | null>(null);
  const [cameraOn, setCameraOn] = useState(false);
  const [cameraError, setCameraError] = useState<string | null>(null);

  const processingRef = useRef(false);
  const lastScanRef = useRef<{ text: string; at: number } | null>(null);

  const selectedEvent = events.find((x) => x.eventId === selectedEventId);

  const loadEvents = useCallback(async () => {
    setLoadingEvents(true);
    setLoadError(null);
    try {
      const data = await getMyCheckInEvents();
      setEvents(data);
      setSelectedEventId((current) =>
        data.some((x) => x.eventId === current) ? current : (data[0]?.eventId ?? ""),
      );
    } catch (err: unknown) {
      setLoadError((err as { message?: string })?.message ?? "Không tải được danh sách sự kiện.");
    } finally {
      setLoadingEvents(false);
    }
  }, []);

  const refreshStats = useCallback(async (eventId: string) => {
    try {
      setStats(await getCheckInStats(eventId));
    } catch {
      setStats(null);
    }
  }, []);

  useEffect(() => {
    void loadEvents();
  }, [loadEvents]);

  useEffect(() => {
    setOutcome(null);
    setStats(null);
    if (selectedEventId) {
      void refreshStats(selectedEventId);
    }
  }, [selectedEventId, refreshStats]);

  const submit = useCallback(
    async (input: TicketInput, mode: "validate" | "checkin") => {
      if (!selectedEventId || processingRef.current) return;
      processingRef.current = true;
      setProcessing(true);
      setOutcome(null);
      try {
        const ticket =
          mode === "checkin"
            ? await checkInTicket(selectedEventId, input, gateName)
            : await validateTicket(selectedEventId, input);
        setOutcome(outcomeFromSuccess(ticket, mode));
        if (mode === "checkin") {
          setManualInput("");
          void refreshStats(selectedEventId);
        }
      } catch (err: unknown) {
        // UC21 ngoại lệ 7: không có phản hồi từ server thì không coi là đã xác nhận.
        setOutcome(
          err instanceof ApiError
            ? outcomeFromError(err.status, (err.body ?? null) as CheckInErrorBody | null)
            : outcomeFromError(0, null),
        );
      } finally {
        processingRef.current = false;
        setProcessing(false);
      }
    },
    [selectedEventId, gateName, refreshStats],
  );

  const handleDecoded = useCallback(
    (text: string) => {
      const now = Date.now();
      const last = lastScanRef.current;
      if (processingRef.current || (last && last.text === text && now - last.at < SAME_CODE_COOLDOWN_MS)) {
        return;
      }
      lastScanRef.current = { text, at: now };
      const input = ticketInputFromText(text);
      if (input) void submit(input, "checkin");
    },
    [submit],
  );

  const manual = ticketInputFromText(manualInput);
  const now = Date.now();
  const windowState = selectedEvent
    ? now < Date.parse(selectedEvent.checkInOpensAt)
      ? "early"
      : now >= Date.parse(selectedEvent.checkInClosesAt)
        ? "closed"
        : "open"
    : null;
  const progress = stats && stats.sold > 0 ? Math.min(100, Math.round((stats.checkedIn / stats.sold) * 100)) : 0;

  return (
    <div className="max-w-2xl mx-auto space-y-5">
      <div>
        <h1 className="text-2xl font-bold text-white flex items-center gap-2">
          <ScanLine className="w-6 h-6 text-emerald-400" />
          Quét vé
        </h1>
        <p className="text-xs text-slate-400 mt-1">
          Quét mã QR trên vé của khách, hoặc nhập mã vé khi QR mờ.
        </p>
      </div>

      {/* Chọn sự kiện (UC21 bước 1) */}
      <section className="bg-[#141A1E] border border-slate-800 rounded-2xl p-5 space-y-3">
        <div className="flex items-center justify-between">
          <label htmlFor="check-in-event" className="text-xs text-slate-400 font-semibold">
            Sự kiện được phân công
          </label>
          <button
            type="button"
            onClick={() => void loadEvents()}
            className="text-xs text-slate-400 hover:text-white inline-flex items-center gap-1"
          >
            <RefreshCw className="w-3.5 h-3.5" /> Tải lại
          </button>
        </div>

        {loadingEvents ? (
          <div className="flex items-center gap-2 text-slate-400 text-xs">
            <Loader2 className="w-4 h-4 animate-spin text-emerald-400" /> Đang tải sự kiện…
          </div>
        ) : loadError ? (
          <p role="alert" className="text-xs text-red-400">{loadError}</p>
        ) : events.length === 0 ? (
          <p className="text-xs text-amber-400 bg-amber-500/10 border border-amber-500/20 rounded-lg px-3 py-2">
            Bạn chưa được phân công sự kiện nào. Ban tổ chức phân công theo email tài khoản của bạn.
          </p>
        ) : (
          <>
            <div className="relative">
              <select
                id="check-in-event"
                value={selectedEventId}
                onChange={(e) => setSelectedEventId(e.target.value)}
                className="w-full bg-slate-900 border border-slate-700 rounded-xl px-3.5 py-2.5 text-xs text-white appearance-none focus:outline-none focus:border-emerald-500 pr-8"
              >
                {events.map((ev) => (
                  <option key={ev.eventId} value={ev.eventId}>
                    {ev.title} — {ev.venueName}
                  </option>
                ))}
              </select>
              <ChevronDown className="w-4 h-4 text-slate-400 absolute right-3 top-2.5 pointer-events-none" />
            </div>

            {selectedEvent && (
              <div className="text-xs text-slate-400 space-y-1">
                <p className="flex items-center gap-1.5">
                  <Clock className="w-3.5 h-3.5" />
                  Giờ check-in: {formatDateTime(selectedEvent.checkInOpensAt)} –{" "}
                  {formatDateTime(selectedEvent.checkInClosesAt)}
                  {windowState === "early" && <span className="text-amber-400">(chưa tới giờ)</span>}
                  {windowState === "closed" && <span className="text-red-400">(đã đóng)</span>}
                </p>
                <p>{selectedEvent.address}</p>
                {selectedEvent.note && <p className="text-slate-300">Ghi chú phân công: {selectedEvent.note}</p>}
              </div>
            )}

            <div>
              <label htmlFor="check-in-gate" className="text-xs text-slate-400 block mb-1">
                Cổng (không bắt buộc)
              </label>
              <input
                id="check-in-gate"
                value={gateName}
                maxLength={100}
                onChange={(e) => setGateName(e.target.value)}
                placeholder="Ví dụ: Cổng A"
                className="w-full bg-slate-900 border border-slate-700 rounded-xl px-3.5 py-2 text-xs text-white focus:outline-none focus:border-emerald-500"
              />
            </div>
          </>
        )}
      </section>

      {selectedEvent && (
        <>
          {/* FR47 */}
          <section className="bg-[#141A1E] border border-slate-800 rounded-2xl p-5 space-y-2">
            <div className="flex items-center justify-between text-xs">
              <span className="text-slate-400 font-semibold">Đã check-in</span>
              <span className="text-white font-bold">
                {stats ? `${stats.checkedIn} / ${stats.sold} vé đã bán` : "—"}
              </span>
            </div>
            <div className="h-2 rounded-full bg-slate-800 overflow-hidden">
              <div className="h-full bg-emerald-500 transition-all" style={{ width: `${progress}%` }} />
            </div>
          </section>

          {/* Quét bằng camera (UC21 bước 2) */}
          <section className="bg-[#141A1E] border border-slate-800 rounded-2xl p-5 space-y-3 text-center">
            {cameraOn ? (
              <QrCamera
                onDecoded={handleDecoded}
                onError={(message) => {
                  setCameraError(message);
                  setCameraOn(false);
                }}
              />
            ) : (
              <p className="text-xs text-slate-400">
                Bật camera rồi đưa mã QR trên vé vào khung hình. Vé hợp lệ được check-in ngay.
              </p>
            )}
            {cameraError && <p role="alert" className="text-xs text-red-400">{cameraError}</p>}
            <button
              type="button"
              onClick={() => {
                setCameraError(null);
                setCameraOn((on) => !on);
              }}
              className={`inline-flex items-center gap-2 px-4 py-2 rounded-xl text-xs font-bold transition-colors ${
                cameraOn
                  ? "bg-slate-800 text-slate-200 hover:bg-slate-700"
                  : "bg-emerald-500 text-slate-950 hover:bg-emerald-400"
              }`}
            >
              {cameraOn ? <CameraOff className="w-4 h-4" /> : <Camera className="w-4 h-4" />}
              {cameraOn ? "Tắt camera" : "Bật camera quét QR"}
            </button>
          </section>

          {/* Nhập mã thủ công (UC21 luồng 2A, FR45) */}
          <section className="bg-[#141A1E] border border-slate-800 rounded-2xl p-5 space-y-2">
            <label htmlFor="ticket-code-input" className="text-xs text-slate-400 block">
              Nhập mã vé (TKT-…) khi QR mờ hoặc không đọc được
            </label>
            <div className="flex flex-col sm:flex-row gap-2">
              <input
                id="ticket-code-input"
                value={manualInput}
                onChange={(e) => setManualInput(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === "Enter" && manual && !processing) void submit(manual, "checkin");
                }}
                placeholder="TKT-XXXX-XXXX-XXXX"
                disabled={processing}
                className="flex-1 bg-slate-900 border border-slate-700 rounded-xl px-3.5 py-2 text-xs text-white focus:outline-none focus:border-emerald-500 disabled:opacity-50"
              />
              <button
                type="button"
                onClick={() => manual && void submit(manual, "validate")}
                disabled={!manual || processing}
                className="px-4 py-2 bg-slate-800 hover:bg-slate-700 text-slate-200 font-semibold text-xs rounded-xl disabled:opacity-50"
              >
                Tra cứu
              </button>
              <button
                type="button"
                onClick={() => manual && void submit(manual, "checkin")}
                disabled={!manual || processing}
                className="px-4 py-2 bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-xs rounded-xl disabled:opacity-50 inline-flex items-center justify-center gap-1.5"
              >
                {processing && <Loader2 className="w-4 h-4 animate-spin" />}
                Check-in
              </button>
            </div>
          </section>
        </>
      )}

      {/* Kết quả (UC21 bước 5, ngoại lệ 1–7) */}
      {outcome && (
        <section
          role="status"
          aria-live="assertive"
          className={`border rounded-2xl p-5 flex gap-4 items-start ${TONE_STYLES[outcome.tone]}`}
        >
          <ToneIcon tone={outcome.tone} />
          <div className="space-y-1 min-w-0">
            <p className="text-lg font-bold">{outcome.title}</p>
            {outcome.detail && <p className="text-sm">{outcome.detail}</p>}
            {outcome.ticket && (
              <dl className="text-xs text-slate-300 grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5 pt-2">
                <dt className="text-slate-500">Mã vé</dt>
                <dd className="font-mono">{outcome.ticket.ticketCode}</dd>
                <dt className="text-slate-500">Hạng vé</dt>
                <dd>{outcome.ticket.ticketTypeName}</dd>
                <dt className="text-slate-500">Khách</dt>
                <dd>
                  {outcome.ticket.customerName} ({outcome.ticket.customerEmail})
                </dd>
              </dl>
            )}
          </div>
        </section>
      )}
    </div>
  );
};
