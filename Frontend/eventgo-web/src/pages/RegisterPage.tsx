import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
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
    setValue,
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
    <div className="register-page-wrapper">
      <header className="register-header">
        <div className="shell register-header-inner">
          <button
            type="button"
            className="register-brand-btn"
            onClick={onNavigateHome}
            aria-label="Về trang chủ EventGo"
          >
            <span className="brand-mark">E</span>
            <span className="brand-text">
              event<span>go</span>
            </span>
          </button>
          <button
            type="button"
            className="register-back-link"
            onClick={onNavigateHome}
          >
            ← Về trang chủ
          </button>
        </div>
      </header>

      <main className="register-main shell">
        <div className="register-card-layout">
          {/* Left Hero / Decorative Banner */}
          <aside className="register-banner">
            <div className="register-banner-overlay" />
            <div className="register-banner-content">
              <span className="register-badge">Tài khoản EventGo</span>
              <h1>Khám phá thế giới sự kiện đỉnh cao.</h1>
              <p>
                Tạo tài khoản để sở hữu vé điện tử nhanh chóng, lưu giữ sự kiện
                yêu thích và nhận nhiều ưu đãi độc quyền.
              </p>

              <div className="register-features">
                <div className="feature-item">
                  <span className="feature-icon">⚡</span>
                  <div>
                    <strong>Mua vé siêu tốc</strong>
                    <small>Thanh toán và nhận QR Code tức thì</small>
                  </div>
                </div>
                <div className="feature-item">
                  <span className="feature-icon">🔒</span>
                  <div>
                    <strong>Bảo mật 100%</strong>
                    <small>Thông tin và lịch sử giao dịch mã hóa an toàn</small>
                  </div>
                </div>
                <div className="feature-item">
                  <span className="feature-icon">✦</span>
                  <div>
                    <strong>Ưu đãi độc quyền</strong>
                    <small>Nhận mã giảm giá sớm cho thành viên</small>
                  </div>
                </div>
              </div>

              <div className="register-quote">
                <p>
                  “EventGo giúp tôi không bao giờ bỏ lỡ các đêm nhạc indie yêu thích tại Sài Gòn.”
                </p>
                <span>— Khán giả thân thiết</span>
              </div>
            </div>
          </aside>

          {/* Right Form Card */}
          <section className="register-form-container">
            {success ? (
              <div className="register-success-view">
                <div className="success-icon-wrap">
                  <svg
                    viewBox="0 0 24 24"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth="2.5"
                    strokeLinecap="round"
                    strokeLinejoin="round"
                  >
                    <polyline points="20 6 9 17 4 12" />
                  </svg>
                </div>
                {confirmationSentAt ? (
                  <>
                    <h2>Kiểm tra hộp thư của bạn</h2>
                    <p>
                      Chúng tôi đã gửi liên kết xác nhận tới <strong>{email}</strong>. Mở email
                      và bấm liên kết để kích hoạt tài khoản, sau đó đăng nhập. Liên kết hết hạn
                      sau 24 giờ. Không thấy email? Hãy xem thư mục Spam hoặc gửi lại.
                    </p>
                  </>
                ) : (
                  <>
                    <h2>Đăng ký thành công!</h2>
                    <p>
                      Tài khoản <strong>{email || fullName}</strong> đã được tạo thành công. Bạn có thể đăng nhập ngay bây giờ để bắt đầu trải nghiệm.
                    </p>
                  </>
                )}
                <div className="success-actions">
                  {confirmationSentAt && (
                    <ResendConfirmationButton
                      email={email}
                      sentAt={confirmationSentAt}
                      className="button full-width border border-white/30 text-white disabled:opacity-50"
                    />
                  )}
                  <button
                    type="button"
                    className="button primary full-width"
                    onClick={() => onNavigateLogin(email)}
                  >
                    Đăng nhập ngay →
                  </button>
                  <button
                    type="button"
                    className="text-link"
                    onClick={onNavigateHome}
                  >
                    Quay về trang chủ
                  </button>
                </div>
              </div>
            ) : (
              <div className="register-form-wrapper">
                <div className="register-form-header">
                  <h2>Tạo tài khoản mới</h2>
                  <p>Chọn phương thức đăng ký nhanh hoặc dùng Email</p>
                </div>

                {/* Đăng ký nhanh bằng Google/Facebook thật (chuyển trang OAuth). */}
                <SocialLoginButtons
                  returnTo="/"
                  disabled={busy}
                  after={
                    <div className="form-divider">
                      <span>Hoặc đăng ký bằng Email</span>
                    </div>
                  }
                />


                {error && (
                  <div className="register-error-alert" role="alert">
                    <span className="error-icon">⚠️</span>
                    <span>{error}</span>
                  </div>
                )}

                <form onSubmit={handleSubmit(onSubmit)} noValidate>
                  <div className="form-group">
                    <label htmlFor="reg-fullname">Họ và tên</label>
                    <div className="input-with-icon">
                      <svg
                        className="input-icon"
                        viewBox="0 0 24 24"
                        fill="none"
                        stroke="currentColor"
                        strokeWidth="1.8"
                      >
                        <circle cx="12" cy="8" r="4" />
                        <path d="M4.5 21a7.5 7.5 0 0 1 15 0" />
                      </svg>
                      <input
                        id="reg-fullname"
                        type="text"
                        placeholder="Nguyễn Văn A"
                        disabled={busy}
                        autoComplete="name"
                        aria-invalid={Boolean(errors.fullName)}
                        className={errors.fullName ? "input-error" : undefined}
                        {...register("fullName")}
                      />
                    </div>
                    {errors.fullName && (
                      <p role="alert" className="form-field-error">
                        {errors.fullName.message}
                      </p>
                    )}
                  </div>

                  <div className="form-group">
                    <label htmlFor="reg-email">Email</label>
                    <div className="input-with-icon">
                      <svg
                        className="input-icon"
                        viewBox="0 0 24 24"
                        fill="none"
                        stroke="currentColor"
                        strokeWidth="1.8"
                      >
                        <path d="M4 4h16c1.1 0 2 .9 2 2v12c0 1.1-.9 2-2 2H4c-1.1 0-2-.9-2-2V6c0-1.1.9-2 2-2z" />
                        <polyline points="22,6 12,13 2,6" />
                      </svg>
                      <input
                        id="reg-email"
                        type="email"
                        placeholder="name@example.com"
                        disabled={busy}
                        autoComplete="email"
                        aria-invalid={Boolean(errors.email)}
                        className={errors.email ? "input-error" : undefined}
                        {...register("email")}
                      />
                    </div>
                    {errors.email && (
                      <p role="alert" className="form-field-error">
                        {errors.email.message}
                      </p>
                    )}
                  </div>

                  <div className="form-group">
                    <label htmlFor="reg-password">Mật khẩu</label>
                    <div className="input-with-icon">
                      <svg
                        className="input-icon"
                        viewBox="0 0 24 24"
                        fill="none"
                        stroke="currentColor"
                        strokeWidth="1.8"
                      >
                        <rect
                          x="3"
                          y="11"
                          width="18"
                          height="11"
                          rx="2"
                          ry="2"
                        />
                        <path d="M7 11V7a5 5 0 0 1 10 0v4" />
                      </svg>
                      <input
                        id="reg-password"
                        type={showPassword ? "text" : "password"}
                        placeholder="Nhập mật khẩu"
                        disabled={busy}
                        autoComplete="new-password"
                        aria-invalid={Boolean(errors.password)}
                        className={errors.password ? "input-error" : undefined}
                        {...register("password")}
                      />
                      <button
                        type="button"
                        className="toggle-password-btn"
                        onClick={() => setShowPassword(!showPassword)}
                        tabIndex={-1}
                        aria-label={
                          showPassword ? "Ẩn mật khẩu" : "Hiện mật khẩu"
                        }
                      >
                        {showPassword ? "🙈" : "👁️"}
                      </button>
                    </div>
                    {errors.password && (
                      <p role="alert" className="form-field-error">
                        {errors.password.message}
                      </p>
                    )}
                  </div>

                  <div className="form-group">
                    <label htmlFor="reg-confirm-password">
                      Xác nhận mật khẩu
                    </label>
                    <div className="input-with-icon">
                      <svg
                        className="input-icon"
                        viewBox="0 0 24 24"
                        fill="none"
                        stroke="currentColor"
                        strokeWidth="1.8"
                      >
                        <rect
                          x="3"
                          y="11"
                          width="18"
                          height="11"
                          rx="2"
                          ry="2"
                        />
                        <path d="M7 11V7a5 5 0 0 1 10 0v4" />
                      </svg>
                      <input
                        id="reg-confirm-password"
                        type={showConfirmPassword ? "text" : "password"}
                        placeholder="Nhập lại mật khẩu"
                        disabled={busy}
                        autoComplete="new-password"
                        aria-invalid={Boolean(errors.confirmPassword)}
                        className={
                          errors.confirmPassword ? "input-error" : undefined
                        }
                        {...register("confirmPassword")}
                      />
                      <button
                        type="button"
                        className="toggle-password-btn"
                        onClick={() =>
                          setShowConfirmPassword(!showConfirmPassword)
                        }
                        tabIndex={-1}
                        aria-label={
                          showConfirmPassword ? "Ẩn mật khẩu" : "Hiện mật khẩu"
                        }
                      >
                        {showConfirmPassword ? "🙈" : "👁️"}
                      </button>
                    </div>
                    {errors.confirmPassword && (
                      <p role="alert" className="form-field-error">
                        {errors.confirmPassword.message}
                      </p>
                    )}
                  </div>

                  {/* Dynamic Password Checklists */}
                  {password.length > 0 && (
                    <div className="password-checklist">
                      <div className={hasMinLength ? "check-pass" : "check-fail"}>
                        <span>{hasMinLength ? "✓" : "○"}</span> Ít nhất 8 ký tự
                      </div>
                      <div className={hasUpperLower ? "check-pass" : "check-fail"}>
                        <span>{hasUpperLower ? "✓" : "○"}</span> Chữ hoa & chữ thường
                      </div>
                      <div className={hasNumber ? "check-pass" : "check-fail"}>
                        <span>{hasNumber ? "✓" : "○"}</span> Chứa chữ số
                      </div>
                      <div className={hasSpecial ? "check-pass" : "check-fail"}>
                        <span>{hasSpecial ? "✓" : "○"}</span> Ký tự đặc biệt (@$!%*?&)
                      </div>
                      {confirmPassword.length > 0 && (
                        <div className={isMatched ? "check-pass" : "check-fail"}>
                          <span>{isMatched ? "✓" : "○"}</span> Mật khẩu khớp
                        </div>
                      )}
                    </div>
                  )}

                  <div className="form-group checkbox-group">
                    <label className="checkbox-label">
                      <input
                        type="checkbox"
                        disabled={busy}
                        aria-invalid={Boolean(errors.agreeTerms)}
                        {...register("agreeTerms")}
                      />
                      <span>
                        Tôi đồng ý với{" "}
                        <a href="#" onClick={(e) => e.preventDefault()}>
                          Điều khoản dịch vụ
                        </a>{" "}
                        và{" "}
                        <a href="#" onClick={(e) => e.preventDefault()}>
                          Chính sách bảo mật
                        </a>{" "}
                        của EventGo
                      </span>
                    </label>
                    {errors.agreeTerms && (
                      <p role="alert" className="form-field-error">
                        {errors.agreeTerms.message}
                      </p>
                    )}
                  </div>

                  <button
                    type="submit"
                    className="button primary full-width register-submit-btn"
                    disabled={busy}
                  >
                    {busy ? (
                      <span className="spinner-text">
                        <span className="spinner" /> Đang đăng ký...
                      </span>
                    ) : (
                      "Đăng ký bằng Email"
                    )}
                  </button>
                </form>

                <div className="register-footer-switch">
                  <span>Đã có tài khoản?</span>{" "}
                  <button
                    type="button"
                    className="text-link-bold"
                    onClick={() => onNavigateLogin(email)}
                  >
                    Đăng nhập ngay
                  </button>
                </div>
              </div>
            )}
          </section>
        </div>
      </main>
    </div>
  );
}
