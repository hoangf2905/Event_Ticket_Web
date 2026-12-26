import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import {
  AlertCircle,
  ArrowLeft,
  ArrowRight,
  Check,
  CheckCircle2,
  Eye,
  EyeOff,
  Loader2,
  Lock,
  Mail,
  User,
} from "lucide-react";
import { api, ApiError } from "../services/api";
import { ResendConfirmationButton } from "../components/auth/ResendConfirmationButton";
import { SocialLoginButtons } from "../components/auth/SocialLoginButtons";
import {
  getPasswordChecks,
  registerSchema,
  type RegisterFormValues,
} from "../schemas/authSchemas";

type RegisterPageProps = {
  onNavigateHome: () => void;
  onNavigateLogin: (email?: string) => void;
};

export default function RegisterPage({
  onNavigateHome,
  onNavigateLogin,
}: RegisterPageProps) {
  const [showPassword, setShowPassword] = useState(false);
  const [showConfirmPassword, setShowConfirmPassword] = useState(false);
  const [error, setError] = useState("");
  const [success, setSuccess] = useState(false);
  // FR07: đăng ký bằng email phải bấm link xác nhận gửi về hộp thư.
  const [confirmationSentAt, setConfirmationSentAt] = useState<number | null>(null);

  const {
    register,
    handleSubmit,
    watch,
    formState: { errors, isSubmitting },
  } = useForm<RegisterFormValues>({
    resolver: zodResolver(registerSchema),
    mode: "onTouched",
    defaultValues: {
      fullName: "",
      email: "",
      password: "",
      confirmPassword: "",
      agreeTerms: true,
    },
  });

  const busy = isSubmitting;
  const fullName = watch("fullName") ?? "";
  const email = watch("email") ?? "";
  const password = watch("password") ?? "";
  const confirmPassword = watch("confirmPassword") ?? "";

  const { hasMinLength, hasUpperLower, hasNumber, hasSpecial, isMatched } =
    getPasswordChecks(password, confirmPassword);

  async function onSubmit(values: RegisterFormValues) {
    setError("");

    try {
      const res = await api<{ message: string; emailConfirmationRequired?: boolean }>("/auth/register", {
        method: "POST",
        body: JSON.stringify({
          fullName: values.fullName.trim(),
          email: values.email.trim(),
          password: values.password,
          confirmPassword: values.confirmPassword,
        }),
      });

      setConfirmationSentAt(res?.emailConfirmationRequired ? Date.now() : null);
      setSuccess(true);
    } catch (caught) {
      if (caught instanceof ApiError) {
        setError(caught.message);
      } else if (caught instanceof Error) {
        setError(caught.message);
      } else {
        setError("Đã xảy ra lỗi khi đăng ký. Vui lòng thử lại.");
      }
    }
  }

  return (
    <div className="min-h-screen bg-[#0d1117] flex items-center justify-center p-4 font-sans">
      <div className="max-w-md w-full bg-[#161b22] border border-slate-800 rounded-2xl p-8 space-y-6 shadow-2xl">
        <div className="text-center space-y-2">
          <button
            type="button"
            onClick={onNavigateHome}
            aria-label="Về trang chủ EventGO"
            className="w-10 h-10 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-black text-lg flex items-center justify-center mx-auto transition-colors cursor-pointer"
          >
            EG
          </button>
          <h1 className="text-2xl font-bold text-white tracking-tight">
            {success
              ? confirmationSentAt
                ? "Kiểm tra hộp thư của bạn"
                : "Đăng ký thành công!"
              : "Đăng ký EventGO"}
          </h1>
          <p className="text-xs text-slate-400">
            {success
              ? confirmationSentAt
                ? "Xác nhận email để kích hoạt tài khoản của bạn"
                : "Tài khoản của bạn đã sẵn sàng để đăng nhập"
              : "Tạo tài khoản mới để đặt vé và lưu sự kiện yêu thích"}
          </p>
        </div>

        {success ? (
          <div className="space-y-4">
            <div
              role="status"
              className="p-4 rounded-xl bg-emerald-500/10 border border-emerald-500/20 text-emerald-400 text-xs flex items-start gap-2.5"
            >
              <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5" />
              <span className="leading-relaxed">
                {confirmationSentAt ? (
                  <>
                    Chúng tôi đã gửi liên kết xác nhận tới{" "}
                    <strong className="text-white">{email}</strong>. Mở email và bấm liên kết để
                    kích hoạt tài khoản, sau đó đăng nhập. Liên kết hết hạn sau 24 giờ. Không thấy
                    email? Hãy xem thư mục Spam hoặc gửi lại.
                  </>
                ) : (
                  <>
                    Tài khoản <strong className="text-white">{email || fullName}</strong> đã được
                    tạo thành công. Bạn có thể đăng nhập ngay bây giờ để bắt đầu trải nghiệm.
                  </>
                )}
              </span>
            </div>

            {confirmationSentAt && (
              <ResendConfirmationButton
                email={email}
                sentAt={confirmationSentAt}
                className="w-full py-2.5 border border-emerald-500/40 hover:bg-emerald-500/10 disabled:opacity-60 text-emerald-400 font-semibold text-xs rounded-xl flex items-center justify-center gap-2 transition-colors cursor-pointer disabled:cursor-not-allowed"
              />
            )}

            <button
              type="button"
              onClick={() => onNavigateLogin(email)}
              className="w-full py-3 bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-xs rounded-xl flex items-center justify-center gap-2 transition-all shadow-lg shadow-emerald-500/20 cursor-pointer"
            >
              <span>Đăng nhập ngay</span>
              <ArrowRight className="w-4 h-4" />
            </button>

            <div className="text-center text-xs text-slate-500 pt-4 border-t border-slate-800">
              <button
                type="button"
                onClick={onNavigateHome}
                className="inline-flex items-center gap-1.5 text-slate-400 hover:text-white transition-colors cursor-pointer"
              >
                <ArrowLeft className="w-3.5 h-3.5" />
                <span>Quay lại trang chủ</span>
              </button>
            </div>
          </div>
        ) : (
          <>
            {error && (
              <div
                role="alert"
                className="p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-red-400 text-xs flex items-start gap-2.5"
              >
                <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
                <span className="leading-relaxed">{error}</span>
              </div>
            )}

            <SocialLoginButtons
              returnTo="/"
              variant="dark"
              disabled={busy}
              after={
                <div className="flex items-center gap-3 text-[11px] text-slate-500">
                  <span className="h-px flex-1 bg-slate-800" />
                  <span>hoặc dùng email</span>
                  <span className="h-px flex-1 bg-slate-800" />
                </div>
              }
            />

            <form onSubmit={handleSubmit(onSubmit)} noValidate className="space-y-4">
              <div>
                <label htmlFor="reg-fullname" className="block text-xs text-slate-400 mb-1.5 font-medium">
                  Họ và tên
                </label>
                <div className="relative">
                  <User className="w-4 h-4 text-slate-500 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
                  <input
                    id="reg-fullname"
                    type="text"
                    placeholder="Nguyễn Văn A"
                    disabled={busy}
                    autoComplete="name"
                    aria-invalid={Boolean(errors.fullName)}
                    {...register("fullName")}
                    className={`w-full bg-slate-900 border rounded-xl pl-9 pr-3.5 py-2.5 text-xs text-white placeholder:text-slate-500 focus:outline-none transition-colors ${
                      errors.fullName
                        ? "border-red-500 focus:border-red-500"
                        : "border-slate-700 focus:border-emerald-500"
                    }`}
                  />
                </div>
                {errors.fullName && (
                  <p role="alert" className="mt-1.5 text-xs text-red-400">
                    {errors.fullName.message}
                  </p>
                )}
              </div>

              <div>
                <label htmlFor="reg-email" className="block text-xs text-slate-400 mb-1.5 font-medium">
                  Email
                </label>
                <div className="relative">
                  <Mail className="w-4 h-4 text-slate-500 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
                  <input
                    id="reg-email"
                    type="email"
                    placeholder="name@example.com"
                    disabled={busy}
                    autoComplete="email"
                    aria-invalid={Boolean(errors.email)}
                    {...register("email")}
                    className={`w-full bg-slate-900 border rounded-xl pl-9 pr-3.5 py-2.5 text-xs text-white placeholder:text-slate-500 focus:outline-none transition-colors ${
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

              <div>
                <label htmlFor="reg-password" className="block text-xs text-slate-400 mb-1.5 font-medium">
                  Mật khẩu
                </label>
                <div className="relative">
                  <Lock className="w-4 h-4 text-slate-500 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
                  <input
                    id="reg-password"
                    type={showPassword ? "text" : "password"}
                    placeholder="Nhập mật khẩu..."
                    disabled={busy}
                    autoComplete="new-password"
                    aria-invalid={Boolean(errors.password)}
                    {...register("password")}
                    className={`w-full bg-slate-900 border rounded-xl pl-9 pr-9 py-2.5 text-xs text-white placeholder:text-slate-500 focus:outline-none transition-colors ${
                      errors.password
                        ? "border-red-500 focus:border-red-500"
                        : "border-slate-700 focus:border-emerald-500"
                    }`}
                  />
                  <button
                    type="button"
                    tabIndex={-1}
                    onClick={() => setShowPassword((prev) => !prev)}
                    aria-label={showPassword ? "Ẩn mật khẩu" : "Hiện mật khẩu"}
                    className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-200 transition-colors cursor-pointer"
                  >
                    {showPassword ? <EyeOff className="w-4 h-4" /> : <Eye className="w-4 h-4" />}
                  </button>
                </div>
                {errors.password && (
                  <p role="alert" className="mt-1.5 text-xs text-red-400">
                    {errors.password.message}
                  </p>
                )}
              </div>

              <div>
                <label
                  htmlFor="reg-confirm-password"
                  className="block text-xs text-slate-400 mb-1.5 font-medium"
                >
                  Xác nhận mật khẩu
                </label>
                <div className="relative">
                  <Lock className="w-4 h-4 text-slate-500 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
                  <input
                    id="reg-confirm-password"
                    type={showConfirmPassword ? "text" : "password"}
                    placeholder="Nhập lại mật khẩu..."
                    disabled={busy}
                    autoComplete="new-password"
                    aria-invalid={Boolean(errors.confirmPassword)}
                    {...register("confirmPassword")}
                    className={`w-full bg-slate-900 border rounded-xl pl-9 pr-9 py-2.5 text-xs text-white placeholder:text-slate-500 focus:outline-none transition-colors ${
                      errors.confirmPassword
                        ? "border-red-500 focus:border-red-500"
                        : "border-slate-700 focus:border-emerald-500"
                    }`}
                  />
                  <button
                    type="button"
                    tabIndex={-1}
                    onClick={() => setShowConfirmPassword((prev) => !prev)}
                    aria-label={showConfirmPassword ? "Ẩn mật khẩu" : "Hiện mật khẩu"}
                    className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-200 transition-colors cursor-pointer"
                  >
                    {showConfirmPassword ? <EyeOff className="w-4 h-4" /> : <Eye className="w-4 h-4" />}
                  </button>
                </div>
                {errors.confirmPassword && (
                  <p role="alert" className="mt-1.5 text-xs text-red-400">
                    {errors.confirmPassword.message}
                  </p>
                )}
              </div>

              {password.length > 0 && (
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-1.5 p-3 rounded-xl bg-slate-900/70 border border-slate-800 text-[11px]">
                  <PasswordCheckItem passed={hasMinLength} label="Ít nhất 8 ký tự" />
                  <PasswordCheckItem passed={hasUpperLower} label="Chữ hoa & chữ thường" />
                  <PasswordCheckItem passed={hasNumber} label="Chứa chữ số" />
                  <PasswordCheckItem passed={hasSpecial} label="Ký tự đặc biệt" />
                  {confirmPassword.length > 0 && (
                    <PasswordCheckItem passed={isMatched} label="Mật khẩu khớp" />
                  )}
                </div>
              )}

              <div>
                <label className="flex items-start gap-2.5 text-xs text-slate-400 leading-relaxed cursor-pointer">
                  <input
                    type="checkbox"
                    disabled={busy}
                    aria-invalid={Boolean(errors.agreeTerms)}
                    {...register("agreeTerms")}
                    className="mt-0.5 h-4 w-4 shrink-0 rounded accent-emerald-500 cursor-pointer"
                  />
                  <span>
                    Tôi đồng ý với{" "}
                    <a
                      href="#"
                      onClick={(e) => e.preventDefault()}
                      className="text-emerald-400 hover:text-emerald-300 hover:underline transition-colors"
                    >
                      Điều khoản dịch vụ
                    </a>{" "}
                    và{" "}
                    <a
                      href="#"
                      onClick={(e) => e.preventDefault()}
                      className="text-emerald-400 hover:text-emerald-300 hover:underline transition-colors"
                    >
                      Chính sách bảo mật
                    </a>{" "}
                    của EventGO
                  </span>
                </label>
                {errors.agreeTerms && (
                  <p role="alert" className="mt-1.5 text-xs text-red-400">
                    {errors.agreeTerms.message}
                  </p>
                )}
              </div>

              <button
                type="submit"
                disabled={busy}
                className="w-full py-3 bg-emerald-500 hover:bg-emerald-400 disabled:opacity-60 text-slate-950 font-bold text-xs rounded-xl flex items-center justify-center gap-2 transition-all shadow-lg shadow-emerald-500/20 cursor-pointer disabled:cursor-not-allowed"
              >
                {busy ? (
                  <>
                    <Loader2 className="w-4 h-4 animate-spin" />
                    <span>Đang đăng ký...</span>
                  </>
                ) : (
                  <>
                    <span>Đăng ký</span>
                    <ArrowRight className="w-4 h-4" />
                  </>
                )}
              </button>
            </form>

            <div className="text-center text-xs text-slate-500 space-y-2 pt-4 border-t border-slate-800">
              <p>
                Đã có tài khoản?{" "}
                <button
                  type="button"
                  onClick={() => onNavigateLogin(email)}
                  className="text-emerald-400 hover:text-emerald-300 hover:underline font-medium transition-colors cursor-pointer"
                >
                  Đăng nhập ngay
                </button>
              </p>
              <p>
                <button
                  type="button"
                  onClick={onNavigateHome}
                  className="inline-flex items-center gap-1.5 text-slate-400 hover:text-white transition-colors cursor-pointer"
                >
                  <ArrowLeft className="w-3.5 h-3.5" />
                  <span>Quay lại trang chủ</span>
                </button>
              </p>
            </div>
          </>
        )}
      </div>
    </div>
  );
}

function PasswordCheckItem({ passed, label }: { passed: boolean; label: string }) {
  return (
    <div
      className={`flex items-center gap-1.5 ${
        passed ? "text-emerald-400 font-medium" : "text-slate-500"
      }`}
    >
      {passed ? (
        <Check className="w-3 h-3 shrink-0" />
      ) : (
        <span className="w-3 h-3 inline-flex items-center justify-center shrink-0">○</span>
      )}
      <span>{label}</span>
    </div>
  );
}
