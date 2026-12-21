import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import {
  Mail,
  ArrowRight,
  ArrowLeft,
  Loader2,
  AlertCircle,
  CheckCircle2,
  RotateCw,
} from "lucide-react";
import { forgotPassword } from "../../services/authService";
import {
  forgotPasswordSchema,
  type ForgotPasswordFormValues,
} from "../../schemas/authSchemas";
import { resendSecondsLeft } from "../../lib/passwordReset";

const NEUTRAL_MESSAGE =
  "Nếu tài khoản tồn tại, hướng dẫn đặt lại mật khẩu sẽ được gửi.";

export const ForgotPasswordPage = () => {
  const [error, setError] = useState<string | null>(null);
  const [submittedMessage, setSubmittedMessage] = useState<string | null>(null);
  // UC03 3A: nhớ email và lúc gửi để cho "Gửi lại" sau 60 giây.
  const [sentTo, setSentTo] = useState<string | null>(null);
  const [sentAt, setSentAt] = useState(0);
  const [now, setNow] = useState(() => Date.now());
  const [resending, setResending] = useState(false);
  const secondsLeft = sentTo ? resendSecondsLeft(sentAt, now) : 0;

  useEffect(() => {
    if (!sentTo || secondsLeft === 0) return;
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, [sentTo, secondsLeft]);

  const send = async (email: string) => {
    setError(null);
    try {
      const res = await forgotPassword(email);
      const at = Date.now();
      setSentTo(email);
      setSentAt(at);
      setNow(at);
      setSubmittedMessage(res?.message || NEUTRAL_MESSAGE);
    } catch (err: unknown) {
      setError(
        (err as { message?: string })?.message ??
          "Không thể gửi yêu cầu đặt lại mật khẩu. Vui lòng thử lại.",
      );
    }
  };

  const resend = async () => {
    if (!sentTo || secondsLeft > 0) return;
    setResending(true);
    try {
      await send(sentTo);
    } finally {
      setResending(false);
    }
  };

  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<ForgotPasswordFormValues>({
    resolver: zodResolver(forgotPasswordSchema),
    mode: "onTouched",
    defaultValues: { email: "" },
  });

  const onSubmit = (values: ForgotPasswordFormValues) =>
    send(values.email.trim());

  return (
    <div className="min-h-screen bg-[#0d1117] flex items-center justify-center p-4 font-sans">
      <div className="max-w-md w-full bg-[#161b22] border border-slate-800 rounded-2xl p-8 space-y-6 shadow-2xl">
        <div className="text-center space-y-2">
          <div className="w-10 h-10 rounded-xl bg-emerald-500 text-slate-950 font-black text-lg flex items-center justify-center mx-auto">
            EG
          </div>
          <h1 className="text-2xl font-bold text-white tracking-tight">
            Quên mật khẩu
          </h1>
          <p className="text-xs text-slate-400">
            Nhập email tài khoản để nhận hướng dẫn đặt lại mật khẩu
          </p>
        </div>

        {error && (
          <div
            role="alert"
            className="p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-red-400 text-xs flex items-start gap-2.5"
          >
            <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
            <span className="leading-relaxed">{error}</span>
          </div>
        )}

        {submittedMessage ? (
          <div className="space-y-4">
            <div className="p-4 rounded-xl bg-emerald-500/10 border border-emerald-500/20 text-emerald-400 text-xs flex items-start gap-2.5">
              <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5" />
              <span className="leading-relaxed">
                {submittedMessage} Liên kết có hiệu lực trong 15 phút. Nhớ kiểm
                tra cả thư mục Spam.
              </span>
            </div>
            <button
              type="button"
              onClick={resend}
              disabled={secondsLeft > 0 || resending}
              className="w-full py-3 bg-slate-800 hover:bg-slate-700 disabled:opacity-60 disabled:hover:bg-slate-800 text-slate-200 font-semibold text-xs rounded-xl flex items-center justify-center gap-2 transition-all"
            >
              {resending ? (
                <Loader2 className="w-4 h-4 animate-spin" />
              ) : (
                <RotateCw className="w-4 h-4" />
              )}
              <span>
                {secondsLeft > 0
                  ? `Gửi lại sau ${secondsLeft} giây`
                  : "Chưa nhận được? Gửi lại"}
              </span>
            </button>
            <Link
              to="/login"
              className="w-full py-3 bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-xs rounded-xl flex items-center justify-center gap-2 transition-all shadow-lg shadow-emerald-500/20"
            >
              <ArrowLeft className="w-4 h-4" />
              <span>Quay lại đăng nhập</span>
            </Link>
          </div>
        ) : (
          <form onSubmit={handleSubmit(onSubmit)} noValidate className="space-y-4">
            <div>
              <label
                htmlFor="forgot-email"
                className="block text-xs text-slate-400 mb-1 font-medium"
              >
                Email
              </label>
              <div className="relative">
                <Mail className="w-4 h-4 text-slate-500 absolute left-3 top-2.5" />
                <input
                  id="forgot-email"
                  type="email"
                  autoComplete="email"
                  disabled={isSubmitting}
                  aria-invalid={Boolean(errors.email)}
                  placeholder="name@example.com"
                  {...register("email")}
                  className={`w-full bg-slate-900 border rounded-xl pl-9 pr-3.5 py-2 text-xs text-white focus:outline-none transition-colors ${
                    errors.email
                      ? "border-red-500 focus:border-red-500"
                      : "border-slate-700 focus:border-emerald-500"
                  }`}
                />
              </div>
              {errors.email && (
                <p role="alert" className="mt-1.5 text-xs text-red-400">
                  {errors.email.message}
                </p>
              )}
            </div>

            <button
              type="submit"
              disabled={isSubmitting}
              className="w-full py-3 bg-emerald-500 hover:bg-emerald-400 disabled:opacity-60 text-slate-950 font-bold text-xs rounded-xl flex items-center justify-center gap-2 transition-all shadow-lg shadow-emerald-500/20"
            >
              {isSubmitting ? (
                <>
                  <Loader2 className="w-4 h-4 animate-spin" />
                  <span>Đang gửi yêu cầu…</span>
                </>
              ) : (
                <>
                  <span>Gửi hướng dẫn đặt lại</span>
                  <ArrowRight className="w-4 h-4" />
                </>
              )}
            </button>
          </form>
        )}

        <div className="text-center text-xs text-slate-500 space-y-2 pt-2 border-t border-slate-800">
          <p>
            Đã nhớ mật khẩu?{" "}
            <Link to="/login" className="text-emerald-400 hover:underline">
              Đăng nhập
            </Link>
          </p>
        </div>
      </div>
    </div>
  );
};
