import { useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { AlertCircle, Loader2 } from "lucide-react";
import { toast } from "sonner";
import { externalSignIn } from "../../services/authService";
import { setAccessToken, setRefreshToken } from "../../services/api";
import { useAuthStore } from "../../stores/useAuthStore";
import { homePathFor, roleFromSystemRoles } from "../../lib/roles";
import { readCallback, type SocialCallbackResult } from "../../lib/socialLogin";
import { useHideUrlToken } from "../../lib/useHideUrlToken";

const PROVIDER_NAMES: Record<string, string> = { google: "Google", facebook: "Facebook" };

// readCallback xóa state khỏi sessionStorage. StrictMode có thể gọi bộ khởi tạo
// useState hai lần; nhớ kết quả theo URL để lần gọi sau không thành "invalid".
let lastCallback: { key: string; result: SocialCallbackResult } | null = null;

function readCallbackOnce(provider: string): SocialCallbackResult {
  const key = `${provider}${window.location.search}`;
  if (lastCallback?.key !== key) {
    lastCallback = {
      key,
      result: readCallback(provider, window.location.search, window.sessionStorage),
    };
  }
  return lastCallback.result;
}

/** Google/Facebook chuyển về đây sau khi người dùng đăng nhập ở trang của họ. */
export const SocialCallbackPage = () => {
  const { provider = "" } = useParams();
  const navigate = useNavigate();
  const { login } = useAuthStore();
  // Đọc một lần (state dùng một lần) trước khi query bị xóa khỏi URL.
  const [result] = useState<SocialCallbackResult>(() => readCallbackOnce(provider));
  useHideUrlToken();

  const [error, setError] = useState<string | null>(() => {
    if (result.kind === "cancelled") return "Bạn đã hủy đăng nhập.";
    if (result.kind === "invalid") {
      return "Phiên đăng nhập không hợp lệ hoặc đã hết hạn. Vui lòng bấm lại nút đăng nhập.";
    }
    return null;
  });
  // StrictMode chạy effect hai lần; code chỉ đổi được một lần.
  const started = useRef(false);
  const providerName = PROVIDER_NAMES[provider] ?? provider;

  useEffect(() => {
    if (result.kind !== "ok" || started.current) return;
    started.current = true;

    externalSignIn(provider, result.code)
      .then((auth) => {
        setAccessToken(auth.accessToken);
        if (auth.refreshToken) setRefreshToken(auth.refreshToken);

        const role = roleFromSystemRoles(auth.user.systemRoles);
        const mustChangePassword = Boolean(auth.user.mustChangePassword);
        login(
          {
            id: auth.user.id,
            email: auth.user.email,
            fullName: auth.user.fullName || auth.user.email.split("@")[0],
            role,
            phoneNumber: auth.user.phoneNumber ?? undefined,
            mustChangePassword,
          },
          auth.accessToken,
          auth.refreshToken,
        );

        toast.success(`Đăng nhập bằng ${providerName} thành công.`);
        navigate(
          result.returnTo === "/" || mustChangePassword
            ? homePathFor(role, mustChangePassword)
            : result.returnTo,
          { replace: true },
        );
      })
      .catch((err: unknown) => {
        setError(
          (err as { message?: string })?.message ??
            "Không thể đăng nhập lúc này. Vui lòng thử lại.",
        );
      });
  }, [result, provider, providerName, login, navigate]);

  return (
    <div className="min-h-screen bg-[#0d1117] flex items-center justify-center p-4 font-sans">
      <div className="max-w-md w-full bg-[#161b22] border border-slate-800 rounded-2xl p-8 space-y-6 shadow-2xl">
        <div className="text-center space-y-2">
          <div className="w-10 h-10 rounded-xl bg-emerald-500 text-slate-950 font-black text-lg flex items-center justify-center mx-auto">
            EG
          </div>
          <h1 className="text-2xl font-bold text-white tracking-tight">
            Đăng nhập bằng {providerName}
          </h1>
        </div>

        {!error && (
          <div role="status" className="flex items-center justify-center gap-2 text-xs text-slate-300">
            <Loader2 className="w-4 h-4 animate-spin" />
            <span>Đang hoàn tất đăng nhập...</span>
          </div>
        )}

        {error && (
          <div className="space-y-4">
            <div
              role="alert"
              className="p-4 rounded-xl bg-red-500/10 border border-red-500/20 text-red-400 text-xs flex items-start gap-2.5"
            >
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
              <span className="leading-relaxed">{error}</span>
            </div>
            <div className="flex gap-3">
              <Link
                to="/login"
                replace
                className="flex-1 py-3 bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-xs rounded-xl flex items-center justify-center transition-all"
              >
                Về trang đăng nhập
              </Link>
              <Link
                to="/register"
                replace
                className="flex-1 py-3 border border-slate-700 hover:border-emerald-500 text-slate-200 font-bold text-xs rounded-xl flex items-center justify-center transition-all"
              >
                Đăng ký bằng email
              </Link>
            </div>
          </div>
        )}
      </div>
    </div>
  );
};
