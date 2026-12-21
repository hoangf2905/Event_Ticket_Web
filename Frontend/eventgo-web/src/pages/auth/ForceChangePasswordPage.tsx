import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { AlertCircle, KeyRound, Loader2 } from "lucide-react";
import { useAuthStore } from "../../stores/useAuthStore";
import { changePassword } from "../../services/authService";
import {
  changePasswordSchema,
  type ChangePasswordFormValues,
} from "../../schemas/authSchemas";

const FIELDS: { name: keyof ChangePasswordFormValues; label: string; autoComplete: string }[] = [
  { name: "currentPassword", label: "Mật khẩu tạm Admin đã cấp", autoComplete: "current-password" },
  { name: "newPassword", label: "Mật khẩu mới", autoComplete: "new-password" },
  { name: "confirmPassword", label: "Nhập lại mật khẩu mới", autoComplete: "new-password" },
];

/**
 * UC01 luồng 6C: tài khoản do Admin tạo phải đổi mật khẩu tạm trước khi dùng hệ thống.
 * Đổi xong server vô hiệu token cũ, nên đăng xuất và đăng nhập lại bằng mật khẩu mới.
 */
export const ForceChangePasswordPage = () => {
  const navigate = useNavigate();
  const { user, logout } = useAuthStore();
  const [error, setError] = useState<string | null>(null);

  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<ChangePasswordFormValues>({
    resolver: zodResolver(changePasswordSchema),
    mode: "onTouched",
    defaultValues: { currentPassword: "", newPassword: "", confirmPassword: "" },
  });

  const onSubmit = async (values: ChangePasswordFormValues) => {
    setError(null);
    try {
      await changePassword(values);
      const email = user?.email;
      logout();
      navigate("/login", {
        replace: true,
        state: { email, notice: "Đã đổi mật khẩu. Đăng nhập lại bằng mật khẩu mới." },
      });
    } catch (err: unknown) {
      setError((err as { message?: string })?.message ?? "Không đổi được mật khẩu.");
    }
  };

  const handleLogout = () => {
    logout();
    navigate("/login", { replace: true });
  };

  return (
    <div className="min-h-screen bg-[#0d1117] flex items-center justify-center p-4 font-sans">
      <div className="max-w-md w-full bg-[#161b22] border border-slate-800 rounded-2xl p-8 space-y-6 shadow-2xl">
        <div className="text-center space-y-2">
          <div className="w-10 h-10 rounded-xl bg-amber-500/15 text-amber-400 border border-amber-500/30 flex items-center justify-center mx-auto">
            <KeyRound className="w-5 h-5" />
          </div>
          <h1 className="text-2xl font-bold text-white tracking-tight">Đổi mật khẩu tạm</h1>
          <p className="text-xs text-slate-400">
            Tài khoản {user?.email ? <span className="text-slate-200">{user.email}</span> : null} đang dùng
            mật khẩu tạm do Admin cấp. Hãy đặt mật khẩu của riêng bạn trước khi tiếp tục.
          </p>
        </div>

        {error && (
          <div role="alert" className="p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-red-400 text-xs flex items-start gap-2.5">
            <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
            <span className="leading-relaxed whitespace-pre-line">{error}</span>
          </div>
        )}

        <form onSubmit={handleSubmit(onSubmit)} noValidate className="space-y-4">
          {FIELDS.map((field) => (
            <div key={field.name}>
              <label htmlFor={`force-${field.name}`} className="block text-xs text-slate-400 mb-1 font-medium">
                {field.label}
              </label>
              <input
                id={`force-${field.name}`}
                type="password"
                autoComplete={field.autoComplete}
                disabled={isSubmitting}
                aria-invalid={Boolean(errors[field.name])}
                {...register(field.name)}
                className={`w-full bg-slate-900 border rounded-xl px-3.5 py-2 text-xs text-white focus:outline-none transition-colors ${
                  errors[field.name]
                    ? "border-red-500 focus:border-red-500"
                    : "border-slate-700 focus:border-emerald-500"
                }`}
              />
              {errors[field.name] && (
                <p role="alert" className="mt-1.5 text-xs text-red-400">
                  {errors[field.name]?.message}
                </p>
              )}
            </div>
          ))}

          <button
            type="submit"
            disabled={isSubmitting}
            className="w-full py-3 bg-emerald-500 hover:bg-emerald-400 disabled:opacity-60 text-slate-950 font-bold text-xs rounded-xl flex items-center justify-center gap-2 transition-all"
          >
            {isSubmitting && <Loader2 className="w-4 h-4 animate-spin" />}
            <span>Đổi mật khẩu</span>
          </button>
        </form>

        <div className="text-center pt-2 border-t border-slate-800">
          <button type="button" onClick={handleLogout} className="text-xs text-slate-400 hover:text-white">
            Đăng xuất
          </button>
        </div>
      </div>
    </div>
  );
};
