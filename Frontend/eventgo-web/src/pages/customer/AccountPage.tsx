import { useCallback, useEffect, useRef, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { toast } from "sonner";
import {
  User,
  Mail,
  Phone,
  Shield,
  Ticket,
  Briefcase,
  Sparkles,
  LogOut,
  CheckCircle2,
  ArrowRight,
  ShieldCheck,
  Calendar,
  Lock,
  Eye,
  EyeOff,
  Loader2,
  AlertCircle,
  Save,
  KeyRound,
  Heart,
  MapPin,
  Clock,
  RefreshCw,
  ShoppingBag,
} from "lucide-react";
import { useAuthStore } from "../../stores/useAuthStore";
import { OrganizerApplicationSection } from "../../components/account/OrganizerApplicationSection";
import { updateProfile, changePassword } from "../../services/authService";
import { getSavedEvents, unsaveEvent } from "../../services/eventService";
import { resolveMediaUrl } from "../../services/api";
import type { SavedEventResponse } from "../../types";
import {
  updateProfileSchema,
  changePasswordSchema,
  getPasswordChecks,
  type UpdateProfileFormValues,
  type ChangePasswordFormValues,
} from "../../schemas/authSchemas";

function formatShortDate(dateStr: string): string {
  const d = new Date(dateStr);
  const hours = d.getHours().toString().padStart(2, "0");
  const minutes = d.getMinutes().toString().padStart(2, "0");
  const day = d.getDate().toString().padStart(2, "0");
  const month = (d.getMonth() + 1).toString().padStart(2, "0");
  const year = d.getFullYear();
  return `${hours}:${minutes} · ${day}.${month}.${year}`;
}

function formatMinPrice(ticketTypes: SavedEventResponse["ticketTypes"]): string {
  if (!ticketTypes || ticketTypes.length === 0) return "Liên hệ BTC";
  const prices = ticketTypes.map((t) => t.price).filter((p) => p >= 0);
  if (prices.length === 0) return "Liên hệ BTC";
  const min = Math.min(...prices);
  return min === 0 ? "Miễn phí" : `Từ ${min.toLocaleString("vi-VN")}đ`;
}

export const AccountPage = () => {
  const { user, updateUser, logout } = useAuthStore();
  const navigate = useNavigate();
  const isRedirectingRef = useRef(false);

  const [activeTab, setActiveTab] = useState<"profile" | "saved">("profile");
  const [savedEvents, setSavedEvents] = useState<SavedEventResponse[]>([]);
  const [loadingSaved, setLoadingSaved] = useState(false);
  const [savedError, setSavedError] = useState<string | null>(null);
  const [unsavingId, setUnsavingId] = useState<string | null>(null);

  const [profileError, setProfileError] = useState<string | null>(null);
  const [profileSuccess, setProfileSuccess] = useState<string | null>(null);

  const [passwordError, setPasswordError] = useState<string | null>(null);
  const [showPasswords, setShowPasswords] = useState({
    current: false,
    next: false,
    confirm: false,
  });

  const {
    register: registerProfile,
    handleSubmit: handleProfileSubmit,
    reset: resetProfile,
    formState: {
      errors: profileErrors,
      isDirty: isProfileDirty,
      isSubmitting: isProfileSubmitting,
    },
  } = useForm<UpdateProfileFormValues>({
    resolver: zodResolver(updateProfileSchema),
    mode: "onTouched",
    defaultValues: {
      fullName: user?.fullName ?? "",
      phoneNumber: user?.phoneNumber ?? "",
    },
  });

  const {
    register: registerPassword,
    handleSubmit: handlePasswordSubmit,
    watch: watchPassword,
    reset: resetPassword,
    formState: {
      errors: passwordErrors,
      isSubmitting: isPasswordSubmitting,
    },
  } = useForm<ChangePasswordFormValues>({
    resolver: zodResolver(changePasswordSchema),
    mode: "onTouched",
    defaultValues: {
      currentPassword: "",
      newPassword: "",
      confirmPassword: "",
    },
  });

  const newPasswordValue = watchPassword("newPassword");
  const confirmPasswordValue = watchPassword("confirmPassword");
  const passwordChecks = getPasswordChecks(
    newPasswordValue ?? "",
    confirmPasswordValue ?? "",
  );

  useEffect(() => {
    if (!user && !isRedirectingRef.current) {
      navigate("/login");
    }
  }, [user, navigate]);

  useEffect(() => {
    if (user) {
      resetProfile({
        fullName: user.fullName ?? "",
        phoneNumber: user.phoneNumber ?? "",
      });
    }
  }, [user, resetProfile]);

  const loadSavedEvents = useCallback(() => {
    if (!user) return;
    setLoadingSaved(true);
    setSavedError(null);
    getSavedEvents()
      .then(setSavedEvents)
      .catch((err: unknown) => {
        setSavedError(
          (err as { message?: string })?.message ??
            "Không thể tải danh sách sự kiện đã lưu.",
        );
      })
      .finally(() => setLoadingSaved(false));
  }, [user]);

  useEffect(() => {
    if (user) {
      loadSavedEvents();
    } else {
      setSavedEvents([]);
    }
  }, [user, loadSavedEvents]);

  const handleRemoveSaved = async (ev: SavedEventResponse) => {
    setUnsavingId(ev.id);
    try {
      await unsaveEvent(ev.id);
      setSavedEvents((prev) => prev.filter((item) => item.id !== ev.id));
      toast.success(`Đã bỏ lưu sự kiện "${ev.title}".`);
    } catch (err: unknown) {
      toast.error(
        (err as { message?: string })?.message ?? "Không thể bỏ lưu sự kiện.",
      );
    } finally {
      setUnsavingId(null);
    }
  };

  if (!user) {
    return null;
  }

  const handleLogout = () => {
    isRedirectingRef.current = true;
    logout();
    navigate("/");
  };

  const onUpdateProfile = async (values: UpdateProfileFormValues) => {
    setProfileError(null);
    setProfileSuccess(null);
    try {
      const updated = await updateProfile({
        fullName: values.fullName,
        phoneNumber: values.phoneNumber,
      });
      updateUser({
        fullName: updated.fullName,
        phoneNumber: updated.phoneNumber ?? undefined,
      });
      resetProfile({
        fullName: updated.fullName,
        phoneNumber: updated.phoneNumber ?? "",
      });
      const msg = "Cập nhật thông tin cá nhân thành công.";
      setProfileSuccess(msg);
      toast.success(msg);
    } catch (err: unknown) {
      const msg =
        (err as { message?: string })?.message ??
        "Không thể cập nhật thông tin cá nhân.";
      setProfileError(msg);
    }
  };

  const onChangePassword = async (values: ChangePasswordFormValues) => {
    setPasswordError(null);
    try {
      const res = await changePassword({
        currentPassword: values.currentPassword,
        newPassword: values.newPassword,
        confirmPassword: values.confirmPassword,
      });
      resetPassword();
      toast.success(
        res.message || "Đổi mật khẩu thành công. Vui lòng đăng nhập lại.",
      );
      const userEmail = user.email;
      isRedirectingRef.current = true;
      logout();
      navigate("/login", {
        replace: true,
        state: { email: userEmail },
      });
    } catch (err: unknown) {
      const msg =
        (err as { message?: string })?.message ?? "Không thể đổi mật khẩu.";
      setPasswordError(msg);
    }
  };

  const roleLabel =
    user.role === "Admin"
      ? "Quản trị viên (Platform Admin)"
      : user.role === "Organizer"
        ? "Ban tổ chức (Organizer)"
        : user.role === "CheckInStaff"
          ? "Nhân viên check-in (Check-in staff)"
          : "Khách hàng (Customer)";

  const passwordFields: {
    key: "current" | "next" | "confirm";
    name: keyof ChangePasswordFormValues;
    label: string;
    placeholder: string;
    autoComplete: string;
  }[] = [
    {
      key: "current",
      name: "currentPassword",
      label: "Mật khẩu hiện tại",
      placeholder: "Nhập mật khẩu hiện tại",
      autoComplete: "current-password",
    },
    {
      key: "next",
      name: "newPassword",
      label: "Mật khẩu mới",
      placeholder: "Nhập mật khẩu mới (tối thiểu 8 ký tự)",
      autoComplete: "new-password",
    },
    {
      key: "confirm",
      name: "confirmPassword",
      label: "Xác nhận mật khẩu mới",
      placeholder: "Nhập lại mật khẩu mới",
      autoComplete: "new-password",
    },
  ];

  return (
    <div className="max-w-5xl mx-auto px-4 py-8">
      {/* Page Header */}
      <div className="mb-8">
        <h1 className="text-2xl sm:text-3xl font-bold text-white flex items-center gap-3">
          <div className="w-10 h-10 rounded-xl bg-emerald-500/10 border border-emerald-500/20 flex items-center justify-center text-emerald-400">
            <User className="w-5 h-5" />
          </div>
          <span>Tài khoản của tôi</span>
        </h1>
        <p className="text-sm text-slate-400 mt-1.5 ml-13">
          Quản lý thông tin cá nhân, bảo mật tài khoản và hoạt động sự kiện của bạn trên EventGO.
        </p>
      </div>

      {/* Profile Overview Banner */}
      <div className="bg-slate-900/60 border border-slate-800 rounded-2xl p-6 sm:p-8 backdrop-blur shadow-xl flex flex-col sm:flex-row items-start sm:items-center justify-between gap-6">
        <div className="flex items-center gap-5">
          <div className="w-20 h-20 rounded-2xl bg-gradient-to-br from-emerald-500/20 to-teal-500/10 border-2 border-emerald-500/30 flex items-center justify-center text-3xl font-extrabold text-emerald-400 shadow-inner shrink-0">
            {user.fullName ? user.fullName.charAt(0).toUpperCase() : "U"}
          </div>

          <div className="space-y-1.5">
            <div className="flex flex-wrap items-center gap-2.5">
              <h2 className="text-xl sm:text-2xl font-bold text-white">{user.fullName}</h2>
              <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-xs font-semibold bg-emerald-500/10 text-emerald-400 border border-emerald-500/20">
                <CheckCircle2 className="w-3 h-3" />
                Đang hoạt động
              </span>
            </div>
            <p className="text-sm text-slate-400 flex items-center gap-1.5">
              <Mail className="w-3.5 h-3.5 text-slate-500" />
              <span>{user.email}</span>
            </p>
            <div className="pt-1">
              <span className="inline-block text-[11px] font-bold tracking-wider uppercase px-2 py-0.5 rounded bg-slate-800 text-slate-300 border border-slate-700/60">
                {user.role}
              </span>
            </div>
          </div>
        </div>

        <button
          onClick={handleLogout}
          className="inline-flex items-center gap-2 px-4 py-2 rounded-xl text-sm font-medium text-red-400 border border-red-500/30 bg-red-500/5 hover:bg-red-500/10 hover:border-red-500/50 transition-colors self-end sm:self-center"
        >
          <LogOut className="w-4 h-4" />
          <span>Đăng xuất</span>
        </button>
      </div>

      {/* Tabs */}
      <div className="mt-6 inline-flex items-center gap-1.5 p-1 rounded-xl bg-slate-900/80 border border-slate-800">
        <button
          type="button"
          onClick={() => setActiveTab("profile")}
          className={`inline-flex items-center gap-2 px-4 py-2 rounded-lg text-xs font-semibold transition-colors ${
            activeTab === "profile"
              ? "bg-emerald-500/15 text-emerald-400 border border-emerald-500/30"
              : "text-slate-400 hover:text-white border border-transparent"
          }`}
        >
          <User className="w-3.5 h-3.5" />
          <span>Hồ sơ & Bảo mật</span>
        </button>
        <button
          type="button"
          onClick={() => setActiveTab("saved")}
          className={`inline-flex items-center gap-2 px-4 py-2 rounded-lg text-xs font-semibold transition-colors ${
            activeTab === "saved"
              ? "bg-rose-500/15 text-rose-400 border border-rose-500/30"
              : "text-slate-400 hover:text-white border border-transparent"
          }`}
        >
          <Heart className="w-3.5 h-3.5" />
          <span>Sự kiện đã lưu ({savedEvents.length})</span>
        </button>
      </div>

      {/* Main Grid */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-6 mt-5">
        {/* Left Column (2 cols) */}
        <div className="lg:col-span-2 space-y-6">
          {activeTab === "saved" ? (
            <section className="bg-slate-900/60 border border-slate-800 rounded-2xl p-6 backdrop-blur space-y-4">
              <div className="flex items-center justify-between gap-2">
                <h3 className="text-base font-bold text-white flex items-center gap-2">
                  <Heart className="w-4 h-4 text-rose-400 fill-rose-400" />
                  <span>Sự kiện đã lưu</span>
                </h3>
                <button
                  type="button"
                  onClick={loadSavedEvents}
                  disabled={loadingSaved}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-300 text-xs transition-colors disabled:opacity-50"
                  title="Làm mới"
                >
                  <RefreshCw
                    className={`w-3.5 h-3.5 ${loadingSaved ? "animate-spin" : ""}`}
                  />
                  <span>Làm mới</span>
                </button>
              </div>

              {loadingSaved ? (
                <div className="flex items-center justify-center py-12 gap-3 text-slate-400">
                  <Loader2 className="w-5 h-5 animate-spin text-emerald-400" />
                  <span className="text-sm">Đang tải sự kiện đã lưu…</span>
                </div>
              ) : savedError ? (
                <div className="flex items-start gap-2 p-4 rounded-xl bg-red-500/10 border border-red-500/20 text-xs text-red-400">
                  <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
                  <span>{savedError}</span>
                </div>
              ) : savedEvents.length === 0 ? (
                <div className="py-12 text-center space-y-3">
                  <div className="w-12 h-12 rounded-2xl bg-slate-800/80 border border-slate-700/60 flex items-center justify-center mx-auto text-slate-500">
                    <Heart className="w-5 h-5" />
                  </div>
                  <p className="text-sm text-slate-400">
                    Bạn chưa lưu sự kiện yêu thích nào.
                  </p>
                  <Link
                    to="/"
                    className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors"
                  >
                    <span>Khám phá sự kiện</span>
                    <ArrowRight className="w-3.5 h-3.5" />
                  </Link>
                </div>
              ) : (
                <div className="space-y-3">
                  {savedEvents.map((ev) => {
                    const coverUrl = resolveMediaUrl(ev.coverImageUrl);
                    const isEnded = new Date(ev.endsAt).getTime() <= Date.now();
                    return (
                      <div
                        key={ev.id}
                        className="flex flex-col sm:flex-row gap-4 p-3.5 rounded-xl bg-slate-950/50 border border-slate-800 hover:border-slate-700 transition-colors"
                      >
                        <Link
                          to={`/events/${ev.id}`}
                          className="sm:w-36 aspect-video sm:aspect-[16/10] shrink-0 rounded-lg overflow-hidden bg-gradient-to-br from-slate-800 to-emerald-950/40 flex items-center justify-center"
                        >
                          {coverUrl ? (
                            <img
                              src={coverUrl}
                              alt={ev.title}
                              className="w-full h-full object-cover"
                            />
                          ) : (
                            <Calendar className="w-6 h-6 text-emerald-400/60" />
                          )}
                        </Link>

                        <div className="flex-1 min-w-0 flex flex-col justify-between gap-2">
                          <div>
                            <div className="flex flex-wrap items-center gap-2 mb-1">
                              <span className="text-[10px] font-bold uppercase tracking-wider px-2 py-0.5 rounded-full bg-emerald-500/10 text-emerald-400 border border-emerald-500/20">
                                {ev.categoryName}
                              </span>
                              {isEnded && (
                                <span className="inline-flex items-center gap-1 text-[10px] font-bold px-2 py-0.5 rounded-full bg-red-500/10 text-red-400 border border-red-500/20">
                                  <Clock className="w-3 h-3" />
                                  Đã kết thúc
                                </span>
                              )}
                            </div>
                            <Link
                              to={`/events/${ev.id}`}
                              className="font-bold text-sm text-white hover:text-emerald-400 transition-colors line-clamp-1"
                            >
                              {ev.title}
                            </Link>
                            <p className="text-xs text-slate-400 mt-1 flex items-center gap-1.5">
                              <Calendar className="w-3.5 h-3.5 text-slate-500 shrink-0" />
                              <span className="truncate">
                                {formatShortDate(ev.startsAt)}
                              </span>
                            </p>
                            <p className="text-xs text-slate-400 mt-0.5 flex items-center gap-1.5">
                              <MapPin className="w-3.5 h-3.5 text-slate-500 shrink-0" />
                              <span className="truncate">
                                {ev.venueName}, {ev.city}
                              </span>
                            </p>
                          </div>

                          <div className="flex flex-wrap items-center justify-between gap-2 pt-2 border-t border-slate-800/80">
                            <span className="text-xs font-bold text-emerald-400">
                              {formatMinPrice(ev.ticketTypes)}
                            </span>
                            <div className="flex items-center gap-2">
                              <Link
                                to={`/events/${ev.id}`}
                                className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-200 text-xs font-medium transition-colors"
                              >
                                <span>Xem chi tiết</span>
                                <ArrowRight className="w-3 h-3" />
                              </Link>
                              <button
                                type="button"
                                onClick={() => handleRemoveSaved(ev)}
                                disabled={unsavingId === ev.id}
                                className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-rose-500/10 hover:bg-rose-500/20 text-rose-400 border border-rose-500/20 text-xs font-semibold transition-colors disabled:opacity-50"
                                title="Bỏ lưu sự kiện"
                              >
                                {unsavingId === ev.id ? (
                                  <Loader2 className="w-3.5 h-3.5 animate-spin" />
                                ) : (
                                  <Heart className="w-3.5 h-3.5 fill-current" />
                                )}
                                <span>Bỏ lưu</span>
                              </button>
                            </div>
                          </div>
                        </div>
                      </div>
                    );
                  })}
                </div>
              )}
            </section>
          ) : (
            <>
              {/* Personal Information Form */}
          <section className="bg-slate-900/60 border border-slate-800 rounded-2xl p-6 backdrop-blur">
            <h3 className="text-base font-bold text-white flex items-center gap-2 mb-4">
              <User className="w-4 h-4 text-emerald-400" />
              <span>Thông tin cá nhân</span>
            </h3>

            <form
              onSubmit={handleProfileSubmit(onUpdateProfile)}
              className="space-y-4"
              noValidate
            >
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                <div>
                  <label
                    htmlFor="profile-fullName"
                    className="block text-xs text-slate-400 font-medium mb-1.5"
                  >
                    Họ và tên <span className="text-red-400">*</span>
                  </label>
                  <div className="relative">
                    <User className="w-4 h-4 text-slate-500 absolute left-3 top-1/2 -translate-y-1/2" />
                    <input
                      id="profile-fullName"
                      type="text"
                      maxLength={150}
                      autoComplete="name"
                      aria-invalid={Boolean(profileErrors.fullName)}
                      {...registerProfile("fullName")}
                      placeholder="Nhập họ và tên"
                      className={`w-full bg-slate-950/60 border rounded-xl pl-9 pr-3 py-2.5 text-sm text-white placeholder:text-slate-600 focus:outline-none transition-colors ${
                        profileErrors.fullName
                          ? "border-red-500 focus:border-red-500"
                          : "border-slate-800 focus:border-emerald-500"
                      }`}
                    />
                  </div>
                  {profileErrors.fullName && (
                    <p role="alert" className="text-xs text-red-400 mt-1">
                      {profileErrors.fullName.message}
                    </p>
                  )}
                </div>

                <div>
                  <label
                    htmlFor="profile-phoneNumber"
                    className="block text-xs text-slate-400 font-medium mb-1.5"
                  >
                    Số điện thoại
                  </label>
                  <div className="relative">
                    <Phone className="w-4 h-4 text-slate-500 absolute left-3 top-1/2 -translate-y-1/2" />
                    <input
                      id="profile-phoneNumber"
                      type="tel"
                      inputMode="numeric"
                      maxLength={11}
                      autoComplete="tel"
                      aria-invalid={Boolean(profileErrors.phoneNumber)}
                      {...registerProfile("phoneNumber")}
                      placeholder="0912345678"
                      className={`w-full bg-slate-950/60 border rounded-xl pl-9 pr-3 py-2.5 text-sm text-white placeholder:text-slate-600 focus:outline-none transition-colors ${
                        profileErrors.phoneNumber
                          ? "border-red-500 focus:border-red-500"
                          : "border-slate-800 focus:border-emerald-500"
                      }`}
                    />
                  </div>
                  {profileErrors.phoneNumber && (
                    <p role="alert" className="text-xs text-red-400 mt-1">
                      {profileErrors.phoneNumber.message}
                    </p>
                  )}
                </div>

                <div className="bg-slate-950/40 border border-slate-800/80 rounded-xl p-3.5">
                  <p className="text-xs text-slate-400 font-medium">Email đăng nhập</p>
                  <p className="text-sm font-semibold text-slate-300 mt-1 truncate">
                    {user.email}
                  </p>
                </div>

                <div className="bg-slate-950/40 border border-slate-800/80 rounded-xl p-3.5">
                  <p className="text-xs text-slate-400 font-medium">Vai trò hệ thống</p>
                  <p className="text-sm font-semibold text-emerald-400 mt-1">
                    {roleLabel}
                  </p>
                </div>
              </div>

              {profileError && (
                <div className="flex items-start gap-2 p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-xs text-red-400 whitespace-pre-line">
                  <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
                  <span>{profileError}</span>
                </div>
              )}

              {profileSuccess && (
                <div className="flex items-center gap-2 p-3 rounded-xl bg-emerald-500/10 border border-emerald-500/20 text-xs text-emerald-400">
                  <CheckCircle2 className="w-4 h-4 shrink-0" />
                  <span>{profileSuccess}</span>
                </div>
              )}

              <div className="flex items-center justify-end gap-2 pt-1">
                {isProfileDirty && (
                  <button
                    type="button"
                    disabled={isProfileSubmitting}
                    onClick={() => {
                      setProfileError(null);
                      setProfileSuccess(null);
                      resetProfile({
                        fullName: user.fullName ?? "",
                        phoneNumber: user.phoneNumber ?? "",
                      });
                    }}
                    className="px-4 py-2 rounded-xl text-xs font-medium text-slate-300 bg-slate-800 hover:bg-slate-700 transition-colors disabled:opacity-50"
                  >
                    Hủy thay đổi
                  </button>
                )}
                <button
                  type="submit"
                  disabled={!isProfileDirty || isProfileSubmitting}
                  className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
                >
                  {isProfileSubmitting ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <Save className="w-3.5 h-3.5" />
                  )}
                  <span>
                    {isProfileSubmitting ? "Đang lưu…" : "Lưu thông tin"}
                  </span>
                </button>
              </div>
            </form>
          </section>

          {/* Change Password Form */}
          <section className="bg-slate-900/60 border border-slate-800 rounded-2xl p-6 backdrop-blur">
            <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2 mb-4">
              <h3 className="text-base font-bold text-white flex items-center gap-2">
                <KeyRound className="w-4 h-4 text-emerald-400" />
                <span>Đổi mật khẩu</span>
              </h3>
              <span className="text-[11px] text-slate-400">
                Tự động đăng xuất sau khi đổi mật khẩu
              </span>
            </div>

            <form
              onSubmit={handlePasswordSubmit(onChangePassword)}
              className="space-y-4"
              noValidate
            >
              <div className="space-y-3.5">
                {passwordFields.map((field) => {
                  const isVisible = showPasswords[field.key];
                  const fieldError = passwordErrors[field.name];
                  return (
                    <div key={field.name}>
                      <label
                        htmlFor={`pwd-${field.name}`}
                        className="block text-xs text-slate-400 font-medium mb-1.5"
                      >
                        {field.label} <span className="text-red-400">*</span>
                      </label>
                      <div className="relative">
                        <Lock className="w-4 h-4 text-slate-500 absolute left-3 top-1/2 -translate-y-1/2" />
                        <input
                          id={`pwd-${field.name}`}
                          type={isVisible ? "text" : "password"}
                          autoComplete={field.autoComplete}
                          placeholder={field.placeholder}
                          {...registerPassword(field.name)}
                          className="w-full bg-slate-950/60 border border-slate-800 rounded-xl pl-9 pr-10 py-2.5 text-sm text-white placeholder:text-slate-600 focus:outline-none focus:border-emerald-500"
                        />
                        <button
                          type="button"
                          onClick={() =>
                            setShowPasswords((prev) => ({
                              ...prev,
                              [field.key]: !prev[field.key],
                            }))
                          }
                          className="absolute right-3 top-1/2 -translate-y-1/2 text-slate-500 hover:text-slate-300"
                          title={isVisible ? "Ẩn mật khẩu" : "Hiện mật khẩu"}
                        >
                          {isVisible ? (
                            <EyeOff className="w-4 h-4" />
                          ) : (
                            <Eye className="w-4 h-4" />
                          )}
                        </button>
                      </div>
                      {fieldError && (
                        <p className="text-xs text-red-400 mt-1">
                          {fieldError.message}
                        </p>
                      )}
                    </div>
                  );
                })}
              </div>

              {newPasswordValue && (
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-1.5 p-3 rounded-xl bg-slate-950/40 border border-slate-800/80 text-[11px]">
                  {[
                    { ok: passwordChecks.hasMinLength, text: "Ít nhất 8 ký tự" },
                    {
                      ok: passwordChecks.hasUpperLower,
                      text: "Gồm chữ hoa & chữ thường",
                    },
                    { ok: passwordChecks.hasNumber, text: "Có ít nhất 1 chữ số" },
                    {
                      ok: passwordChecks.hasSpecial,
                      text: "Có ít nhất 1 ký tự đặc biệt",
                    },
                    {
                      ok: passwordChecks.isMatched,
                      text: "Mật khẩu xác nhận trùng khớp",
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

              {passwordError && (
                <div className="flex items-start gap-2 p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-xs text-red-400 whitespace-pre-line">
                  <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
                  <span>{passwordError}</span>
                </div>
              )}

              <div className="flex items-center justify-between gap-3 pt-1">
                <p className="text-[11px] text-slate-400">
                  Vì lý do bảo mật, các phiên đăng nhập cũ sẽ bị hủy sau khi đổi mật khẩu.
                </p>
                <button
                  type="submit"
                  disabled={isPasswordSubmitting}
                  className="shrink-0 inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors disabled:opacity-50"
                >
                  {isPasswordSubmitting ? (
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                  ) : (
                    <KeyRound className="w-3.5 h-3.5" />
                  )}
                  <span>
                    {isPasswordSubmitting ? "Đang xử lý…" : "Đổi mật khẩu"}
                  </span>
                </button>
              </div>
            </form>
          </section>

          {/* Quick Actions / Shortcuts */}
          <section className="bg-slate-900/60 border border-slate-800 rounded-2xl p-6 backdrop-blur">
            <h3 className="text-base font-bold text-white flex items-center gap-2 mb-4">
              <Sparkles className="w-4 h-4 text-emerald-400" />
              <span>Lối tắt & Dịch vụ của bạn</span>
            </h3>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5">
              <Link
                to="/my-tickets"
                className="group p-4 rounded-xl bg-slate-950/40 border border-slate-800/80 hover:border-emerald-500/40 hover:bg-slate-800/40 transition-all flex flex-col justify-between"
              >
                <div>
                  <div className="w-9 h-9 rounded-lg bg-emerald-500/10 border border-emerald-500/20 flex items-center justify-center text-emerald-400 mb-3 group-hover:scale-105 transition-transform">
                    <Ticket className="w-4 h-4" />
                  </div>
                  <h4 className="font-semibold text-white text-sm group-hover:text-emerald-400 transition-colors">
                    Vé của tôi
                  </h4>
                  <p className="text-xs text-slate-400 mt-1 leading-relaxed">
                    Kiểm tra danh sách vé đã mua, xuất trình mã QR check-in sự kiện.
                  </p>
                </div>
                <div className="flex items-center gap-1 text-xs font-medium text-emerald-400 mt-4">
                  <span>Xem vé ngay</span>
                  <ArrowRight className="w-3.5 h-3.5 group-hover:translate-x-1 transition-transform" />
                </div>
              </Link>

              <Link
                to="/my-orders"
                className="group p-4 rounded-xl bg-slate-950/40 border border-slate-800/80 hover:border-emerald-500/40 hover:bg-slate-800/40 transition-all flex flex-col justify-between"
              >
                <div>
                  <div className="w-9 h-9 rounded-lg bg-emerald-500/10 border border-emerald-500/20 flex items-center justify-center text-emerald-400 mb-3 group-hover:scale-105 transition-transform">
                    <ShoppingBag className="w-4 h-4" />
                  </div>
                  <h4 className="font-semibold text-white text-sm group-hover:text-emerald-400 transition-colors">
                    Đơn hàng của tôi
                  </h4>
                  <p className="text-xs text-slate-400 mt-1 leading-relaxed">
                    Xem lịch sử đơn hàng, chi tiết thanh toán và tiếp tục trả các đơn chờ.
                  </p>
                </div>
                <div className="flex items-center gap-1 text-xs font-medium text-emerald-400 mt-4">
                  <span>Xem đơn hàng</span>
                  <ArrowRight className="w-3.5 h-3.5 group-hover:translate-x-1 transition-transform" />
                </div>
              </Link>

              {/* BR13: chỉ Ban tổ chức đã được duyệt mới vào kênh BTC. */}
              {user.role === "Organizer" && (
                <Link
                  to="/organizer"
                  className="group p-4 rounded-xl bg-slate-950/40 border border-slate-800/80 hover:border-emerald-500/40 hover:bg-slate-800/40 transition-all flex flex-col justify-between"
                >
                  <div>
                    <div className="w-9 h-9 rounded-lg bg-emerald-500/10 border border-emerald-500/20 flex items-center justify-center text-emerald-400 mb-3 group-hover:scale-105 transition-transform">
                      <Briefcase className="w-4 h-4" />
                    </div>
                    <h4 className="font-semibold text-white text-sm group-hover:text-emerald-400 transition-colors">
                      Kênh Ban tổ chức
                    </h4>
                    <p className="text-xs text-slate-400 mt-1 leading-relaxed">
                      Tạo sự kiện mới, thiết lập loại vé và quản lý lượt quét check-in.
                    </p>
                  </div>
                  <div className="flex items-center gap-1 text-xs font-medium text-emerald-400 mt-4">
                    <span>Truy cập kênh BTC</span>
                    <ArrowRight className="w-3.5 h-3.5 group-hover:translate-x-1 transition-transform" />
                  </div>
                </Link>
              )}

              <Link
                to="/"
                className="group p-4 rounded-xl bg-slate-950/40 border border-slate-800/80 hover:border-emerald-500/40 hover:bg-slate-800/40 transition-all flex flex-col justify-between"
              >
                <div>
                  <div className="w-9 h-9 rounded-lg bg-emerald-500/10 border border-emerald-500/20 flex items-center justify-center text-emerald-400 mb-3 group-hover:scale-105 transition-transform">
                    <Calendar className="w-4 h-4" />
                  </div>
                  <h4 className="font-semibold text-white text-sm group-hover:text-emerald-400 transition-colors">
                    Khám phá sự kiện
                  </h4>
                  <p className="text-xs text-slate-400 mt-1 leading-relaxed">
                    Khám phá các đêm nhạc, hội thảo, thể thao hot nhất trên EventGO.
                  </p>
                </div>
                <div className="flex items-center gap-1 text-xs font-medium text-emerald-400 mt-4">
                  <span>Tìm sự kiện</span>
                  <ArrowRight className="w-3.5 h-3.5 group-hover:translate-x-1 transition-transform" />
                </div>
              </Link>

              {user.role === "Admin" && (
                <Link
                  to="/admin"
                  className="group p-4 rounded-xl bg-slate-950/40 border border-slate-800/80 hover:border-red-500/40 hover:bg-slate-800/40 transition-all flex flex-col justify-between"
                >
                  <div>
                    <div className="w-9 h-9 rounded-lg bg-red-500/10 border border-red-500/20 flex items-center justify-center text-red-400 mb-3 group-hover:scale-105 transition-transform">
                      <Shield className="w-4 h-4" />
                    </div>
                    <h4 className="font-semibold text-white text-sm group-hover:text-red-400 transition-colors">
                      Cổng quản trị Admin
                    </h4>
                    <p className="text-xs text-slate-400 mt-1 leading-relaxed">
                      Phê duyệt sự kiện, quản lý người dùng và giám sát giao dịch.
                    </p>
                  </div>
                  <div className="flex items-center gap-1 text-xs font-medium text-red-400 mt-4">
                    <span>Vào cổng Admin</span>
                    <ArrowRight className="w-3.5 h-3.5 group-hover:translate-x-1 transition-transform" />
                  </div>
                </Link>
              )}
            </div>
          </section>

          {/* FR10: Khách hàng đăng ký làm Ban tổ chức (UC04 luồng 3B). */}
          {user.role === "Customer" && <OrganizerApplicationSection />}
            </>
          )}
        </div>

        {/* Right Column (1 col) */}
        <div className="space-y-6">
          {/* Membership & Status Card */}
          <section className="bg-slate-900/60 border border-slate-800 rounded-2xl p-6 backdrop-blur">
            <div className="flex items-center gap-2.5 mb-3">
              <ShieldCheck className="w-5 h-5 text-emerald-400" />
              <h3 className="text-base font-bold text-white">Thành viên EventGO</h3>
            </div>
            <p className="text-xs text-slate-400 leading-relaxed">
              Tài khoản của bạn đã được xác thực an toàn. Bạn có thể đặt vé trực tuyến, tải vé điện tử về điện thoại và nhận vé ngay tức thì qua email.
            </p>

            <div className="mt-5 pt-5 border-t border-slate-800/80 space-y-3">
              <div className="flex items-center justify-between text-xs">
                <span className="text-slate-400">Trạng thái bảo mật</span>
                <span className="text-emerald-400 font-semibold flex items-center gap-1">
                  <CheckCircle2 className="w-3.5 h-3.5" />
                  JWT Secured
                </span>
              </div>
              <div className="flex items-center justify-between text-xs">
                <span className="text-slate-400">Thời hạn phiên</span>
                <span className="text-slate-300 font-medium">Tự động làm mới</span>
              </div>
            </div>
          </section>

          {/* Support / Quick Help Card */}
          <section className="bg-slate-900/60 border border-slate-800 rounded-2xl p-6 backdrop-blur">
            <h3 className="text-base font-bold text-white mb-2">Hỗ trợ khách hàng</h3>
            <p className="text-xs text-slate-400 leading-relaxed mb-4">
              Cần trợ giúp về đơn hàng, đổi vé hoặc có thắc mắc kỹ thuật? Đội ngũ CSKH EventGO luôn sẵn sàng hỗ trợ bạn.
            </p>
            <div className="bg-slate-950/40 border border-slate-800/80 rounded-xl p-3 text-xs space-y-1">
              <p className="text-slate-400">Email hỗ trợ:</p>
              <p className="font-semibold text-emerald-400">support@eventgo.vn</p>
            </div>
          </section>
        </div>
      </div>
    </div>
  );
};
