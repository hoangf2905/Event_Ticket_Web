import { useEffect, useState } from "react";
import { Loader2, MailCheck } from "lucide-react";
import { toast } from "sonner";
import { resendConfirmation } from "../../services/authService";
import { resendSecondsLeft } from "../../lib/passwordReset";

type Props = {
  email: string;
  /** Lúc link vừa được gửi (ms), để chờ 60 giây trước khi cho gửi lại. */
  sentAt?: number | null;
  className?: string;
};

/** Nút "Gửi lại email xác nhận" có thời gian chờ 60 giây (FR07). */
export function ResendConfirmationButton({ email, sentAt = null, className }: Props) {
  const [lastSentAt, setLastSentAt] = useState<number | null>(sentAt);
  const [now, setNow] = useState(() => Date.now());
  const [sending, setSending] = useState(false);

  const secondsLeft = lastSentAt ? resendSecondsLeft(lastSentAt, now) : 0;

  useEffect(() => {
    if (secondsLeft <= 0) return;
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, [secondsLeft]);

  const disabled = sending || secondsLeft > 0 || !email.trim();

  async function handleClick() {
    setSending(true);
    try {
      const res = await resendConfirmation(email);
      toast.success(res?.message || "Đã gửi lại liên kết xác nhận.");
      const sent = Date.now();
      setLastSentAt(sent);
      setNow(sent);
    } catch (err: unknown) {
      toast.error((err as { message?: string })?.message ?? "Không gửi lại được. Vui lòng thử lại.");
    } finally {
      setSending(false);
    }
  }

  return (
    <button type="button" onClick={handleClick} disabled={disabled} className={className}>
      {sending ? (
        <Loader2 className="w-4 h-4 animate-spin" />
      ) : (
        <MailCheck className="w-4 h-4" />
      )}
      <span>
        {secondsLeft > 0
          ? `Gửi lại email xác nhận sau ${secondsLeft} giây`
          : "Gửi lại email xác nhận"}
      </span>
    </button>
  );
}
