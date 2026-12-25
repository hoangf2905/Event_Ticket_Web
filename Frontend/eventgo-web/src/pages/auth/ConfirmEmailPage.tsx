import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { AlertCircle, ArrowRight, CheckCircle2, Loader2, Mail } from "lucide-react";
import { confirmEmail } from "../../services/authService";
import { CONFIRM_TOKEN_INVALID, hasErrorCode, readConfirmToken } from "../../lib/emailConfirmation";
import { useHideUrlToken } from "../../lib/useHideUrlToken";
import { ResendConfirmationButton } from "../../components/auth/ResendConfirmationButton";

type Status = "confirming" | "confirmed" | "invalid" | "error";

/** Trang mở từ liên kết trong email xác nhận đăng ký (FR07, UC01 luồng 6A). */
export const ConfirmEmailPage = () => {
  // Đọc một lần trước khi query bị xóa khỏi URL.
  const [token] = useState(() => readConfirmToken(window.location.search));
  useHideUrlToken();

  const [status, setStatus] = useState<Status>(token ? "confirming" : "invalid");
  const [message, setMessage] = useState<string | null>(null);
  const [email, setEmail] = useState("");
  // StrictMode chạy effect hai lần; token chỉ dùng được một lần nên chỉ gọi một lần.
  const started = useRef(false);

  useEffect(() => {
    if (!token || started.current) return;
    started.current = true;
    confirmEmail(token)
      .then(() => setStatus("confirmed"))
      .catch((err: unknown) => {
        if (hasErrorCode(err, CONFIRM_TOKEN_INVALID)) {
          setStatus("invalid");
          return;
        }
        setMessage((err as { message?: string })?.message ?? null);
        setStatus("error");
      });
  }, [token]);

  return (
    <div className="min-h-screen bg-[#0d1117] flex items-center justify-center p-4 font-sans">
      <div className="max-w-md w-full bg-[#161b22] border border-slate-800 rounded-2xl p-8 space-y-6 shadow-2xl">
        <div className="text-center space-y-2">
          <div className="w-10 h-10 rounded-xl bg-emerald-500 text-slate-950 font-black text-lg flex items-center justify-center mx-auto">
            EG
          </div>
          <h1 className="text-2xl font-bold text-white tracking-tight">Xác nhận email</h1>
        </div>

        {status === "confirming" && (
          <div role="status" className="flex items-center justify-center gap-2 text-xs text-slate-300">
            <Loader2 className="w-4 h-4 animate-spin" />
            <span>Đang xác nhận email của bạn...</span>
          </div>
        )}

        {status === "confirmed" && (
          <div className="space-y-4">
            <div
              role="status"
              className="p-4 rounded-xl bg-emerald-500/10 border border-emerald-500/20 text-emerald-400 text-xs flex items-start gap-2.5"
            >
              <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5" />
              <span className="leading-relaxed">
                Xác nhận email thành công. Tài khoản của bạn đã được kích hoạt.
              </span>
            </div>
            <Link
              to="/login"
              replace
              className="w-full py-3 bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-xs rounded-xl flex items-center justify-center gap-2 transition-all shadow-lg shadow-emerald-500/20"
            >
              <span>Đăng nhập</span>
              <ArrowRight className="w-4 h-4" />
            </Link>
          </div>
        )}

        {(status === "invalid" || status === "error") && (
          <div className="space-y-4">
            <div
              role="alert"
              className="p-4 rounded-xl bg-red-500/10 border border-red-500/20 text-red-400 text-xs flex items-start gap-2.5"
            >
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
              <span className="leading-relaxed">
                {status === "invalid"
                  ? "Liên kết xác nhận không hợp lệ, đã hết hạn hoặc đã được sử dụng. Nếu bạn đã xác nhận rồi, hãy đăng nhập; nếu chưa, nhập email để nhận liên kết mới."
                  : message ?? "Không thể xác nhận email lúc này. Vui lòng thử lại sau."}
              </span>
            </div>

            <div>
              <label htmlFor="confirm-email" className="block text-xs text-slate-400 mb-1 font-medium">
                Email đăng ký
              </label>
              <div className="relative">
                <Mail className="w-4 h-4 text-slate-500 absolute left-3 top-2.5" />
                <input
                  id="confirm-email"
                  type="email"
                  autoComplete="email"
                  placeholder="name@example.com"
                  value={email}
                  onChange={(event) => setEmail(event.target.value)}
                  className="w-full bg-slate-900 border border-slate-700 focus:border-emerald-500 rounded-xl pl-9 pr-3.5 py-2 text-xs text-white focus:outline-none transition-colors"
                />
              </div>
            </div>

            <ResendConfirmationButton
              email={email}
              className="w-full py-3 bg-emerald-500 hover:bg-emerald-400 disabled:opacity-60 text-slate-950 font-bold text-xs rounded-xl flex items-center justify-center gap-2 transition-all"
            />

            <p className="text-center text-xs text-slate-500">
              <Link to="/login" className="text-emerald-400 hover:underline">
                Về trang đăng nhập
              </Link>
            </p>
          </div>
        )}
      </div>
    </div>
  );
};
