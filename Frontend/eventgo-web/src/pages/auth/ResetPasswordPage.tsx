import { useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { toast } from "sonner";
import {
  Lock,
  Eye,
  EyeOff,
  ArrowRight,
  Loader2,
  AlertCircle,
  CheckCircle2,
} from "lucide-react";
import { resetPassword } from "../../services/authService";
import {
  resetPasswordSchema,
  getPasswordChecks,
  type ResetPasswordFormValues,
} from "../../schemas/authSchemas";
import { isResetTokenInvalid, readResetToken } from "../../lib/passwordReset";

/**
 * OWASP: trang đặt lại không gửi Referer (token nằm trong URL) và token được
 * xóa khỏi thanh địa chỉ/lịch sử ngay khi đọc xong, chỉ giữ trong bộ nhớ.
 */
function useHideResetToken() {
  useEffect(() => {
    const meta = document.createElement("meta");
    meta.name = "referrer";
    meta.content = "no-referrer";
    document.head.appendChild(meta);
    if (window.location.search) {
      window.history.replaceState(
        window.history.state,
        "",
        window.location.pathname,
      );
    }
    return () => meta.remove();
  }, []);
}

export const ResetPasswordPage = () => {
  const navigate = useNavigate();

  // Đọc một lần trước khi query bị xóa khỏi URL.
  const [tokenFromLink] = useState(() => readResetToken(window.location.search));
  useHideResetToken();

  const [linkExpired, setLinkExpired] = useState(false);
  const hasValidParams = Boolean(tokenFromLink) && !linkExpired;

  const [error, setError] = useState<string | null>(null);
  const [showNewPassword, setShowNewPassword] = useState(false);
  const [showConfirmPassword, setShowConfirmPassword] = useState(false);

  const {
    register,
    handleSubmit,
    watch,
    formState: { errors, isSubmitting },
  } = useForm<ResetPasswordFormValues>({
    resolver: zodResolver(resetPasswordSchema),
    mode: "onTouched",
    defaultValues: {
      token: tokenFromLink ?? "",
      newPassword: "",
      confirmPassword: "",
    },
  });

  const newPasswordValue = watch("newPassword");
  const confirmPasswordValue = watch("confirmPassword");
  const passwordChecks = getPasswordChecks(
    newPasswordValue ?? "",
    confirmPasswordValue ?? "",
  );

  const onSubmit = async (values: ResetPasswordFormValues) => {
    setError(null);
    try {
      const res = await resetPassword({
        token: values.token,
        newPassword: values.newPassword,
        confirmPassword: values.confirmPassword,
      });
      toast.success(
        res?.message || "Đặt lại mật khẩu thành công. Vui lòng đăng nhập lại.",
      );
      // OWASP: không tự đăng nhập, người dùng đăng nhập lại như bình thường.
      navigate("/login", { replace: true });
    } catch (err: unknown) {
      if (isResetTokenInvalid(err)) {
        setLinkExpired(true);
        return;
      }
      setError(
        (err as { message?: string })?.message ??
          "Không thể đặt lại mật khẩu. Liên kết có thể đã hết hạn hoặc không hợp lệ.",
      );
    }
  };

  return (
    <div className="min-h-screen bg-[#0d1117] flex items-center justify-center p-4 font-sans">
      <div className="max-w-md w-full bg-[#161b22] border border-slate-800 rounded-2xl p-8 space-y-6 shadow-2xl">
        <div className="text-center space-y-2">
          <div className="w-10 h-10 rounded-xl bg-emerald-500 text-slate-950 font-black text-lg flex items-center justify-center mx-auto">
            EG
          </div>
          <h1 className="text-2xl font-bold text-white tracking-tight">
            Đặt lại mật khẩu
          </h1>
          <p className="text-xs text-slate-400">
            Thiết lập mật khẩu mới cho tài khoản EventGO của bạn
          </p>
        </div>

        {!hasValidParams ? (
          <div className="space-y-4">
            <div
              role="alert"
              className="p-4 rounded-xl bg-red-500/10 border border-red-500/20 text-red-400 text-xs flex items-start gap-2.5"
            >
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
              <span className="leading-relaxed">
                {linkExpired
                  ? "Liên kết đặt lại mật khẩu đã hết hạn hoặc đã được sử dụng."
                  : "Liên kết đặt lại mật khẩu không hợp lệ hoặc thiếu mã xác thực."}{" "}
                Vui lòng yêu cầu gửi lại email đặt lại mật khẩu.
              </span>
            </div>
            <Link
              to="/forgot-password"
              className="w-full py-3 bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-xs rounded-xl flex items-center justify-center gap-2 transition-all shadow-lg shadow-emerald-500/20"
            >
              <span>Yêu cầu liên kết mới</span>
              <ArrowRight className="w-4 h-4" />
            </Link>
          </div>
        ) : (
          <>
            {error && (
              <div
                role="alert"
                className="p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-red-400 text-xs flex items-start gap-2.5 whitespace-pre-line"
              >
                <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
                <span className="leading-relaxed">{error}</span>
              </div>
            )}

            <form
              onSubmit={handleSubmit(onSubmit)}
              noValidate
              className="space-y-4"
            >
              <input type="hidden" {...register("token")} />

              <div>
                <label
                  htmlFor="reset-new-password"
                  className="block text-xs text-slate-400 mb-1 font-medium"
                >
                  Mật khẩu mới
                </label>
                <div className="relative">
                  <Lock className="w-4 h-4 text-slate-500 absolute left-3 top-2.5" />
                  <input
                    id="reset-new-password"
                    type={showNewPassword ? "text" : "password"}
                    autoComplete="new-password"
                    disabled={isSubmitting}
                    aria-invalid={Boolean(errors.newPassword)}
                    placeholder="Tối thiểu 8 ký tự…"
                    {...register("newPassword")}
                    className={`w-full bg-slate-900 border rounded-xl pl-9 pr-9 py-2 text-xs text-white focus:outline-none transition-colors ${
                      errors.newPassword
                        ? "border-red-500 focus:border-red-500"
                        : "border-slate-700 focus:border-emerald-500"
                    }`}
                  />
                  <button
                    type="button"
                    tabIndex={-1}
                    onClick={() => setShowNewPassword((prev) => !prev)}
                    aria-label={showNewPassword ? "Ẩn mật khẩu" : "Hiện mật khẩu"}
                    className="absolute right-2.5 top-2 text-slate-400 hover:text-slate-200 transition-colors"
                  >
                    {showNewPassword ? (
                      <EyeOff className="w-4 h-4" />
                    ) : (
                      <Eye className="w-4 h-4" />
                    )}
                  </button>
                </div>
                {errors.newPassword && (
                  <p role="alert" className="mt-1.5 text-xs text-red-400">
                    {errors.newPassword.message}
                  </p>
                )}
              </div>

              <div>
                <label
                  htmlFor="reset-confirm-password"
                  className="block text-xs text-slate-400 mb-1 font-medium"
                >
                  Xác nhận mật khẩu mới
                </label>
                <div className="relative">
                  <Lock className="w-4 h-4 text-slate-500 absolute left-3 top-2.5" />
                  <input
                    id="reset-confirm-password"
                    type={showConfirmPassword ? "text" : "password"}
                    autoComplete="new-password"
                    disabled={isSubmitting}
                    aria-invalid={Boolean(errors.confirmPassword)}
                    placeholder="Nhập lại mật khẩu mới…"
                    {...register("confirmPassword")}
                    className={`w-full bg-slate-900 border rounded-xl pl-9 pr-9 py-2 text-xs text-white focus:outline-none transition-colors ${
                      errors.confirmPassword
                        ? "border-red-500 focus:border-red-500"
                        : "border-slate-700 focus:border-emerald-500"
                    }`}
                  />
                  <button
                    type="button"
                    tabIndex={-1}
                    onClick={() => setShowConfirmPassword((prev) => !prev)}
                    aria-label={
                      showConfirmPassword ? "Ẩn mật khẩu" : "Hiện mật khẩu"
                    }
                    className="absolute right-2.5 top-2 text-slate-400 hover:text-slate-200 transition-colors"
                  >
                    {showConfirmPassword ? (
                      <EyeOff className="w-4 h-4" />
                    ) : (
                      <Eye className="w-4 h-4" />
                    )}
                  </button>
                </div>
                {errors.confirmPassword && (
                  <p role="alert" className="mt-1.5 text-xs text-red-400">
                    {errors.confirmPassword.message}
                  </p>
                )}
              </div>

              {newPasswordValue && (
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-1.5 p-3 rounded-xl bg-slate-900/60 border border-slate-800 text-[11px]">
                  {[
                    { ok: passwordChecks.hasMinLength, text: "Ít nhất 8 ký tự" },
                    {
                      ok: passwordChecks.hasUpperLower,
                      text: "Gồm chữ hoa & thường",
                    },
                    { ok: passwordChecks.hasNumber, text: "Ít nhất 1 chữ số" },
                    {
                      ok: passwordChecks.hasSpecial,
                      text: "Ít nhất 1 ký tự đặc biệt",
                    },
                    {
                      ok: passwordChecks.isMatched,
                      text: "Mật khẩu khớp nhau",
                    },
                  ].map((rule) => (
                    <div
                      key={rule.text}
                      className={`flex items-center gap-1.5 ${
                        rule.ok ? "text-emerald-400" : "text-slate-500"
                      }`}
                    >
                      <CheckCircle2 className="w-3.5 h-3.5 shrink-0" />
                      <span>{rule.text}</span>
                    </div>
                  ))}
                </div>
              )}

              <button
                type="submit"
                disabled={isSubmitting}
                className="w-full py-3 bg-emerald-500 hover:bg-emerald-400 disabled:opacity-60 text-slate-950 font-bold text-xs rounded-xl flex items-center justify-center gap-2 transition-all shadow-lg shadow-emerald-500/20"
              >
                {isSubmitting ? (
                  <>
                    <Loader2 className="w-4 h-4 animate-spin" />
                    <span>Đang đặt lại mật khẩu…</span>
                  </>
                ) : (
                  <>
                    <span>Xác nhận đặt lại mật khẩu</span>
                    <ArrowRight className="w-4 h-4" />
                  </>
                )}
              </button>
            </form>
          </>
        )}

        <div className="text-center text-xs text-slate-500 space-y-2 pt-2 border-t border-slate-800">
          <p>
            <Link to="/login" className="text-slate-400 hover:text-white">
              Quay lại đăng nhập
            </Link>
          </p>
        </div>
      </div>
    </div>
  );
};
