import { useState, useEffect } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { api, ApiError, setAccessToken, setRefreshToken } from "../services/api";
import { useAuthStore } from "../stores/useAuthStore";
import { loginSchema, type LoginFormValues } from "../schemas/authSchemas";
import { roleFromSystemRoles } from "../lib/roles";
import { SocialLoginButtons } from "./auth/SocialLoginButtons";

type UserResponse = {
  id: string;
  fullName: string;
  email: string;
  systemRoles?: string[];
  createdAt: string;
};

type AuthResponse = {
  accessToken: string;
  refreshToken?: string;
  refreshTokenExpiresAt?: string;
  tokenType: string;
  expiresAt: string;
  user: UserResponse;
};

type OrganizationResponse = {
  id: string;
  name: string;
  myRole: string;
};

type Props = {
  open: boolean;
  onClose: () => void;
  onUserChange: (name: string | null) => void;
  onOpenRegister?: () => void;
  initialEmail?: string;
};

export default function AccountPanel({
  open,
  onClose,
  onUserChange,
  onOpenRegister,
  initialEmail = "",
}: Props) {
  const [user, setUser] = useState<UserResponse | null>(null);
  const [organizations, setOrganizations] = useState<OrganizationResponse[]>([]);
  const [organizationsLoaded, setOrganizationsLoaded] = useState(false);
  const [actionBusy, setActionBusy] = useState(false);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");

  const {
    register,
    handleSubmit,
    setValue,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<LoginFormValues>({
    resolver: zodResolver(loginSchema),
    mode: "onTouched",
    defaultValues: {
      email: initialEmail,
      password: "",
    },
  });

  const busy = isSubmitting || actionBusy;

  useEffect(() => {
    if (initialEmail) {
      setValue("email", initialEmail);
    }
  }, [initialEmail, setValue]);

  useEffect(() => {
    if (!open) {
      setError("");
      setMessage("");
      return;
    }
    const storeUser = useAuthStore.getState().user;
    if (storeUser && !user) {
      setUser({
        id: storeUser.id,
        fullName: storeUser.fullName,
        email: storeUser.email,
        createdAt: new Date().toISOString(),
      });
    }
  }, [open]);

  function clearSession() {
    setAccessToken(null);
    setRefreshToken(null);
    useAuthStore.getState().logout();
    setUser(null);
    setOrganizations([]);
    setOrganizationsLoaded(false);
    onUserChange(null);
  }

  function reportError(caught: unknown) {
    if (caught instanceof ApiError && caught.status === 401) {
      clearSession();
    }

    setError(
      caught instanceof Error
        ? caught.message
        : "Đã xảy ra lỗi. Vui lòng thử lại."
    );
  }

  async function onSubmit(values: LoginFormValues) {
    const email = values.email.trim();
    const password = values.password;

    setMessage("");
    setError("");

    try {
      clearSession();

      const auth = await api<AuthResponse>("/auth/login", {
        method: "POST",
        body: JSON.stringify({ email, password }),
      });

      setAccessToken(auth.accessToken);
      if (auth.refreshToken) {
        setRefreshToken(auth.refreshToken);
      }

      // Kiểm tra token thật sự dùng được trên endpoint bảo vệ.
      let currentUser: UserResponse;

      try {
        currentUser = await api<UserResponse>("/auth/me");
      } catch (caught) {
        setAccessToken(null);
        setRefreshToken(null);
        throw caught;
      }

      useAuthStore.getState().login(
        {
          id: currentUser.id,
          email: currentUser.email,
          fullName: currentUser.fullName,
          role: roleFromSystemRoles(currentUser.systemRoles),
        },
        auth.accessToken,
        auth.refreshToken
      );

      setUser(currentUser);
      onUserChange(currentUser.fullName);
      reset({ email: currentUser.email, password: "" });
      setMessage("");
      onClose();
      window.scrollTo({ top: 0, behavior: "smooth" });
    } catch (caught) {
      reportError(caught);
    }
  }

  async function loadOrganizations() {
    setActionBusy(true);
    setError("");
    setMessage("");

    try {
      const result = await api<OrganizationResponse[]>(
        "/organizations/mine"
      );

      setOrganizations(result);
      setOrganizationsLoaded(true);
    } catch (caught) {
      reportError(caught);
    } finally {
      setActionBusy(false);
    }
  }

  // Component vẫn được giữ mounted để không mất phiên khi đóng popup.
  if (!open) return null;

  return (
    <div
      className="modal-backdrop"
      onMouseDown={() => {
        if (!busy) onClose();
      }}
    >
      <section
        className="login-modal"
        role="dialog"
        aria-modal="true"
        aria-label={user ? "Tài khoản" : "Đăng nhập EventGO"}
        onMouseDown={(event) => event.stopPropagation()}
        style={{ maxHeight: "90vh", overflowY: "auto" }}
      >
        <button
          type="button"
          className="modal-close"
          onClick={onClose}
          disabled={busy}
          aria-label="Đóng"
        >
          ×
        </button>

        <span className="brand-mark">E</span>

        <h2>
          {user ? `Xin chào, ${user.fullName}` : "Đăng nhập EventGO"}
        </h2>

        {error && (
          <p role="alert" style={{ color: "#b42318", whiteSpace: "pre-line" }}>
            {error}
          </p>
        )}

        {message && <p role="status">{message}</p>}

        {user ? (
          <div>
            <p>{user.email}</p>

            <button
              type="button"
              className="button primary"
              disabled={busy}
              onClick={loadOrganizations}
            >
              {busy ? "Đang tải..." : "Xem tổ chức của tôi"}
            </button>

            {organizationsLoaded && organizations.length === 0 && (
              <p style={{ marginTop: "12px" }}>Bạn chưa tham gia tổ chức nào.</p>
            )}

            <ul style={{ paddingLeft: "20px", marginTop: "12px" }}>
              {organizations.map((organization) => (
                <li key={organization.id}>
                  <strong>{organization.name}</strong> — {organization.myRole}
                </li>
              ))}
            </ul>

            <button
              type="button"
              className="text-link"
              style={{ marginTop: "16px", cursor: "pointer" }}
              disabled={busy}
              onClick={() => {
                clearSession();
                setMessage("");
                setError("");
              }}
            >
              Đăng xuất
            </button>
          </div>
        ) : (
          <>
            <SocialLoginButtons
              returnTo="/"
              className="social-register-group modal-social-group"
              disabled={busy}
              after={
                <div className="form-divider">
                  <span>hoặc dùng Email</span>
                </div>
              }
            />

            <form onSubmit={handleSubmit(onSubmit)} noValidate>
              <label>
                Email
                <input
                  type="email"
                  autoComplete="email"
                  disabled={busy}
                  aria-invalid={Boolean(errors.email)}
                  className={errors.email ? "input-error" : undefined}
                  {...register("email")}
                />
              </label>
              {errors.email && (
                <p role="alert" className="form-field-error">
                  {errors.email.message}
                </p>
              )}

              <label>
                Mật khẩu
                <input
                  type="password"
                  autoComplete="current-password"
                  disabled={busy}
                  aria-invalid={Boolean(errors.password)}
                  className={errors.password ? "input-error" : undefined}
                  {...register("password")}
                />
              </label>
              {errors.password && (
                <p role="alert" className="form-field-error">
                  {errors.password.message}
                </p>
              )}

              <button type="submit" className="button primary" disabled={busy}>
                {busy ? "Đang xử lý..." : "Đăng nhập"}
              </button>
            </form>

            <button
              type="button"
              className="text-link"
              style={{ marginTop: "16px", cursor: "pointer", display: "inline-block" }}
              disabled={busy}
              onClick={() => {
                onClose();
                if (onOpenRegister) {
                  onOpenRegister();
                } else {
                  window.history.pushState({}, "", "/register");
                  window.dispatchEvent(new PopStateEvent("popstate"));
                }
              }}
            >
              Chưa có tài khoản? Đăng ký ngay
            </button>
          </>
        )}
      </section>
    </div>
  );
}