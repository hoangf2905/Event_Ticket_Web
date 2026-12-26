import { useEffect, useState, type ReactNode } from "react";
import { getExternalProviders, type ExternalProvider } from "../../services/authService";
import { startSocialLogin } from "../../lib/socialLogin";

interface SocialLoginButtonsProps {
  /** Trang quay về sau khi đăng nhập thành công (đường dẫn nội bộ). */
  returnTo: string;
  className?: string;
  disabled?: boolean;
  /** Giao diện sáng cho modal cũ hoặc tối cho các trang /login, /register. */
  variant?: "light" | "dark";
  /** Hiện sau các nút (vd. dòng "Hoặc dùng Email"); ẩn cùng các nút khi chưa cấu hình. */
  after?: ReactNode;
}

const LABELS: Record<ExternalProvider["provider"], string> = {
  google: "Google",
  facebook: "Facebook",
};

function ProviderIcon({
  provider,
  dark,
}: {
  provider: ExternalProvider["provider"];
  dark?: boolean;
}) {
  const iconClass = dark ? "w-4 h-4 shrink-0" : "social-icon";
  if (provider === "google") {
    return (
      <svg className={iconClass} viewBox="0 0 24 24" aria-hidden="true">
        <path fill="#4285F4" d="M22.56 12.25c0-.78-.07-1.53-.2-2.25H12v4.26h5.92c-.26 1.37-1.04 2.53-2.21 3.31v2.77h3.57c2.08-1.92 3.28-4.74 3.28-8.09z"/>
        <path fill="#34A853" d="M12 23c2.97 0 5.46-.98 7.28-2.66l-3.57-2.77c-.98.66-2.23 1.06-3.71 1.06-2.86 0-5.29-1.93-6.16-4.53H2.18v2.84C3.99 20.53 7.7 23 12 23z"/>
        <path fill="#FBBC05" d="M5.84 14.09c-.22-.66-.35-1.36-.35-2.09s.13-1.43.35-2.09V7.06H2.18C1.43 8.55 1 10.22 1 12s.43 3.45 1.18 4.94l2.85-2.22.81-.63z"/>
        <path fill="#EA4335" d="M12 5.38c1.62 0 3.06.56 4.21 1.64l3.15-3.15C17.45 2.09 14.97 1 12 1 7.7 1 3.99 3.47 2.18 7.06l3.66 2.84c.87-2.6 3.3-4.52 6.16-4.52z"/>
      </svg>
    );
  }

  return (
    <svg className={iconClass} viewBox="0 0 24 24" fill="#1877F2" aria-hidden="true">
      <path d="M24 12.073c0-6.627-5.373-12-12-12s-12 5.373-12 12c0 5.99 4.388 10.954 10.125 11.854v-8.385H7.078v-3.47h3.047V9.43c0-3.007 1.792-4.669 4.533-4.669 1.312 0 2.686.235 2.686.235v2.953H15.83c-1.491 0-1.956.925-1.956 1.874v2.25h3.328l-.532 3.47h-2.796v8.385C19.612 23.027 24 18.062 24 12.073z"/>
    </svg>
  );
}

/**
 * Nút đăng nhập Google/Facebook thật: chuyển sang trang của nhà cung cấp,
 * quay về /auth/callback/:provider. Ẩn hết nếu backend chưa cấu hình nhà cung cấp nào.
 */
export function SocialLoginButtons({
  returnTo,
  className,
  disabled,
  variant = "light",
  after,
}: SocialLoginButtonsProps) {
  const [providers, setProviders] = useState<ExternalProvider[]>([]);
  const [leaving, setLeaving] = useState(false);

  useEffect(() => {
    let active = true;
    getExternalProviders()
      .then((items) => {
        if (active) setProviders(items.filter((item) => item.provider in LABELS));
      })
      .catch(() => {
        if (active) setProviders([]);
      });
    return () => {
      active = false;
    };
  }, []);

  useEffect(() => {
    // Bấm Back từ trang Google/Facebook: trình duyệt có thể khôi phục trang cũ
    // (bfcache) với nút vẫn đang khóa.
    const onPageShow = (event: PageTransitionEvent) => {
      if (event.persisted) setLeaving(false);
    };
    window.addEventListener("pageshow", onPageShow);
    return () => window.removeEventListener("pageshow", onPageShow);
  }, []);

  if (providers.length === 0) return null;

  function go(item: ExternalProvider) {
    setLeaving(true);
    window.location.assign(
      startSocialLogin(item.provider, item.authorizationUrl, returnTo, window.sessionStorage),
    );
  }

  const isDark = variant === "dark";
  const groupClass = isDark
    ? (className ??
      `grid gap-2.5 ${providers.length >= 2 ? "grid-cols-1 sm:grid-cols-2" : "grid-cols-1"}`)
    : (className ?? "social-register-group");
  const buttonClass = (provider: ExternalProvider["provider"]) =>
    isDark
      ? `h-10 inline-flex items-center justify-center gap-2 px-3 rounded-xl border border-slate-700 bg-slate-900 hover:bg-slate-800 ${
          provider === "google" ? "hover:border-[#4285F4]/70" : "hover:border-[#1877F2]/70"
        } disabled:opacity-60 text-slate-100 text-xs font-semibold transition-colors cursor-pointer disabled:cursor-not-allowed`
      : `social-btn ${provider}-btn`;

  return (
    <>
      <div className={groupClass} data-count={providers.length}>
        {providers.map((item) => (
          <button
            key={item.provider}
            type="button"
            className={buttonClass(item.provider)}
            disabled={disabled || leaving}
            onClick={() => go(item)}
          >
            <ProviderIcon provider={item.provider} dark={isDark} />
            <span>{LABELS[item.provider]}</span>
          </button>
        ))}
      </div>
      {after}
    </>
  );
}
