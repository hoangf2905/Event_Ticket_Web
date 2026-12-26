import { useState } from "react";
import { useNavigate, useLocation, Link } from "react-router-dom";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { Lock, Mail, ArrowLeft, ArrowRight, Loader2, AlertCircle, Eye, EyeOff } from "lucide-react";
import { useAuthStore } from "../../stores/useAuthStore";
import { api, ApiError, setAccessToken, setRefreshToken } from "../../services/api";
import { loginSchema, type LoginFormValues } from "../../schemas/authSchemas";
import { UserRole } from "../../types";
import { homePathFor, roleFromSystemRoles } from "../../lib/roles";
import { EMAIL_NOT_CONFIRMED, hasErrorCode } from "../../lib/emailConfirmation";
import { ResendConfirmationButton } from "../../components/auth/ResendConfirmationButton";
import { SocialLoginButtons } from "../../components/auth/SocialLoginButtons";

type BackendAuthResponse = {
  accessToken: string;
  refreshToken?: string;
  refreshTokenExpiresAt?: string;
  tokenType: string;
  expiresAt: string;
  user: {
    id: string;
    fullName: string;
    email: string;
    phoneNumber?: string;
    systemRoles?: string[];
    mustChangePassword?: boolean;
  };
};

export const LoginPage = () => {
  const navigate = useNavigate();
  const location = useLocation();
  const locationState = location.state as {
    from?: { pathname: string; search?: string; hash?: string };
    email?: string;
    notice?: string;
  } | null;
  // Giữ cả query và hash (vd. /account#organizer-application) khi quay lại trang đích.
  const from = locationState?.from
    ? `${locationState.from.pathname}${locationState.from.search ?? ""}${locationState.from.hash ?? ""}`
    : undefined;
  const initialEmail = locationState?.email ?? "";
  const { login } = useAuthStore();
  const [showPassword, setShowPassword] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // FR07: đúng mật khẩu nhưng chưa bấm link xác nhận email.
  const [unconfirmedEmail, setUnconfirmedEmail] = useState<string | null>(null);

  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<LoginFormValues>({
    resolver: zodResolver(loginSchema),
    mode: "onTouched",
    defaultValues: {
      email: initialEmail,
      password: "",
    },
  });

  const onSubmit = async (values: LoginFormValues) => {
    setError(null);
    setUnconfirmedEmail(null);

    try {
      const auth = await api<BackendAuthResponse>("/auth/login", {
        method: "POST",
        body: JSON.stringify({
          email: values.email.trim(),
          password: values.password,
        }),
      });

      setAccessToken(auth.accessToken);
      if (auth.refreshToken) {
        setRefreshToken(auth.refreshToken);
      }

      // BR13: vai lấy từ vai hệ thống, không suy ra từ việc là thành viên tổ chức.
      const determinedRole: UserRole = roleFromSystemRoles(auth.user.systemRoles);
      const mustChangePassword = Boolean(auth.user.mustChangePassword);

      login(
        {
          id: auth.user.id,
          email: auth.user.email,
          fullName: auth.user.fullName || auth.user.email.split("@")[0],
          role: determinedRole,
          phoneNumber: auth.user.phoneNumber,
          mustChangePassword,
        },
        auth.accessToken,
        auth.refreshToken
      );

      // Mật khẩu tạm phải đổi trước (UC01 6C); sau đó quay lại trang đích trước đó
      // (ví dụ từ /organizer) nếu có, không thì về trang chính của vai.
      if (from && !mustChangePassword) {
        navigate(from, { replace: true });
      } else {
        navigate(homePathFor(determinedRole, mustChangePassword), { replace: true });
      }
    } catch (err: unknown) {
      if (hasErrorCode(err, EMAIL_NOT_CONFIRMED)) {
        setUnconfirmedEmail(values.email.trim());
      }
      if (err instanceof ApiError) {
        setError(err.message);
      } else if (err instanceof Error) {
        setError(err.message);
      } else {
        setError("Đăng nhập thất bại. Vui lòng kiểm tra lại email và mật khẩu.");
      }
    }
  };

  return (
    <div className="min-h-screen bg-[#0d1117] flex items-center justify-center p-4 font-sans">
      <div className="max-w-md w-full bg-[#161b22] border border-slate-800 rounded-2xl p-8 space-y-6 shadow-2xl">
        <div className="text-center space-y-2">
          <Link
            to="/"
            aria-label="Về trang chủ EventGO"
            className="w-10 h-10 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-black text-lg flex items-center justify-center mx-auto transition-colors"
          >
            EG
          </Link>
          <h1 className="text-2xl font-bold text-white tracking-tight">Đăng nhập EventGO</h1>
          <p className="text-xs text-slate-400">Nhập email và mật khẩu tài khoản của bạn</p>
        </div>

        {locationState?.notice && !error && (
          <div role="status" className="p-3 rounded-xl bg-emerald-500/10 border border-emerald-500/20 text-emerald-400 text-xs">
            {locationState.notice}
          </div>
        )}

        {error && (
          <div role="alert" className="p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-red-400 text-xs flex items-start gap-2.5">
            <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
            <span className="leading-relaxed">{error}</span>
          </div>
        )}

        {unconfirmedEmail && (
          <ResendConfirmationButton
            email={unconfirmedEmail}
            className="w-full py-2.5 border border-emerald-500/40 hover:bg-emerald-500/10 disabled:opacity-60 text-emerald-400 font-semibold text-xs rounded-xl flex items-center justify-center gap-2 transition-all"
          />
        )}

        <SocialLoginButtons
          returnTo={from ?? "/"}
          variant="dark"
          disabled={isSubmitting}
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
            <label htmlFor="login-email" className="block text-xs text-slate-400 mb-1.5 font-medium">
              Email
            </label>
            <div className="relative">
              <Mail className="w-4 h-4 text-slate-500 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
              <input
                id="login-email"
                type="email"
                autoComplete="email"
                disabled={isSubmitting}
                aria-invalid={Boolean(errors.email)}
                placeholder="name@example.com"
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
            <div className="flex items-center justify-between mb-1.5">
              <label htmlFor="login-password" className="block text-xs text-slate-400 font-medium">
                Mật khẩu
              </label>
              <Link
                to="/forgot-password"
                className="text-xs text-emerald-400 hover:text-emerald-300 hover:underline transition-colors"
              >
                Quên mật khẩu?
              </Link>
            </div>
            <div className="relative">
              <Lock className="w-4 h-4 text-slate-500 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
              <input
                id="login-password"
                type={showPassword ? "text" : "password"}
                autoComplete="current-password"
                disabled={isSubmitting}
                aria-invalid={Boolean(errors.password)}
                placeholder="Nhập mật khẩu..."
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

          <button
            type="submit"
            disabled={isSubmitting}
            className="w-full py-3 bg-emerald-500 hover:bg-emerald-400 disabled:opacity-60 text-slate-950 font-bold text-xs rounded-xl flex items-center justify-center gap-2 transition-all shadow-lg shadow-emerald-500/20 cursor-pointer disabled:cursor-not-allowed"
          >
            {isSubmitting ? (
              <>
                <Loader2 className="w-4 h-4 animate-spin" />
                <span>Đang xác thực...</span>
              </>
            ) : (
              <>
                <span>Đăng nhập</span>
                <ArrowRight className="w-4 h-4" />
              </>
            )}
          </button>
        </form>

        <div className="text-center text-xs text-slate-500 space-y-2 pt-4 border-t border-slate-800">
          <p>
            Chưa có tài khoản?{" "}
            <Link
              to="/register"
              className="text-emerald-400 hover:text-emerald-300 hover:underline font-medium transition-colors"
            >
              Đăng ký ngay
            </Link>
          </p>
          <p>
            <Link
              to="/"
              className="inline-flex items-center gap-1.5 text-slate-400 hover:text-white transition-colors"
            >
              <ArrowLeft className="w-3.5 h-3.5" />
              <span>Quay lại trang chủ</span>
            </Link>
          </p>
        </div>
      </div>
    </div>
  );
};
