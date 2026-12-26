import { useCallback, useEffect, useRef, useState } from "react";
import { useLocation, useNavigate } from "react-router-dom";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { toast } from "sonner";
import {
  AlertCircle,
  ArrowRight,
  Briefcase,
  CheckCircle2,
  Clock,
  Loader2,
  Send,
} from "lucide-react";
import { ApiError, refreshAccessToken } from "../../services/api";
import { getCurrentUser } from "../../services/authService";
import {
  getMyOrganizerApplications,
  submitOrganizerApplication,
} from "../../services/organizerApplicationService";
import {
  organizerApplicationSchema,
  type OrganizerApplicationFormValues,
} from "../../schemas/organizerApplicationSchema";
import { useAuthStore } from "../../stores/useAuthStore";
import { roleFromSystemRoles } from "../../lib/roles";
import { applicationView } from "../../lib/organizerApplications";
import type { OrganizerApplicationResponse } from "../../types";

export const ORGANIZER_APPLICATION_ANCHOR = "organizer-application";

/** BR15: hiển thị giờ Việt Nam. */
function formatVietnamTime(value: string): string {
  return new Date(value).toLocaleString("vi-VN", {
    timeZone: "Asia/Ho_Chi_Minh",
    hour: "2-digit",
    minute: "2-digit",
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
  });
}

const baseInputClass =
  "w-full bg-slate-950/60 border rounded-xl px-3 py-2.5 text-sm text-white placeholder:text-slate-600 focus:outline-none transition-colors";
const fieldClass = (hasError: boolean) =>
  `${baseInputClass} ${
    hasError
      ? "border-red-500 focus:border-red-500"
      : "border-slate-800 focus:border-emerald-500"
  }`;

/**
 * FR10, UC04 luồng 3B: Khách hàng đăng ký làm Ban tổ chức và theo dõi kết quả.
 * Hiển thị theo yêu cầu mới nhất (xem applicationView): chưa có, bị từ chối hoặc
 * đã bị Admin thu hồi vai thì hiện form; đang chờ thì hiện trạng thái;
 * được duyệt và đang có vai thì cho vào kênh Ban tổ chức.
 */
export function OrganizerApplicationSection() {
  const navigate = useNavigate();
  const location = useLocation();
  const updateUser = useAuthStore((state) => state.updateUser);
  const sectionRef = useRef<HTMLElement>(null);

  const [latest, setLatest] = useState<OrganizerApplicationResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [entering, setEntering] = useState(false);

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<OrganizerApplicationFormValues>({
    resolver: zodResolver(organizerApplicationSchema),
    mode: "onTouched",
    defaultValues: {
      organizationName: "",
      contactEmail: "",
      contactPhone: "",
      description: "",
    },
  });

  const load = useCallback(async () => {
    setLoading(true);
    setLoadError(null);
    try {
      const applications = await getMyOrganizerApplications();
      const newest = applications[0] ?? null;
      setLatest(newest);
      // Bị từ chối hoặc bị thu hồi vai: điền lại thông tin cũ để sửa rồi gửi lại.
      const view = applicationView(newest);
      if (newest && (view === "rejected" || view === "revoked")) {
        reset({
          organizationName: newest.organizationName,
          contactEmail: newest.contactEmail,
          contactPhone: newest.contactPhone,
          description: newest.description,
        });
      }
    } catch (err: unknown) {
      setLoadError((err as { message?: string })?.message ?? "Không tải được yêu cầu.");
    } finally {
      setLoading(false);
    }
  }, [reset]);

  useEffect(() => {
    void load();
  }, [load]);

  // Link "Đăng ký làm Ban tổ chức" ở menu trỏ tới /account#organizer-application.
  useEffect(() => {
    if (!loading && location.hash === `#${ORGANIZER_APPLICATION_ANCHOR}`) {
      sectionRef.current?.scrollIntoView({ behavior: "smooth", block: "start" });
    }
  }, [loading, location.hash]);

  const onSubmit = async (values: OrganizerApplicationFormValues) => {
    try {
      const created = await submitOrganizerApplication(values);
      setLatest(created);
      toast.success("Đã gửi yêu cầu. Admin sẽ xem xét và thông báo kết quả qua email.");
    } catch (err: unknown) {
      const message = (err as { message?: string })?.message ?? "Không gửi được yêu cầu.";
      toast.error(message);
      // UC04 ngoại lệ 4: đã có yêu cầu chờ duyệt (hoặc đã là BTC) thì hiện trạng thái hiện tại.
      if (err instanceof ApiError && err.status === 409) {
        await load();
      }
    }
  };

  // UC22 bước 6: vai mới có hiệu lực từ lần làm mới token kế tiếp.
  const enterOrganizerArea = async () => {
    setEntering(true);
    try {
      const token = await refreshAccessToken();
      if (!token) {
        toast.error("Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại để dùng quyền Ban tổ chức.");
        return;
      }

      const me = await getCurrentUser();
      const role = roleFromSystemRoles(me.systemRoles);
      updateUser({ role });
      if (role === "Organizer") {
        navigate("/organizer");
      } else {
        toast.error("Tài khoản chưa có vai Ban tổ chức. Vui lòng thử lại sau.");
      }
    } catch (err: unknown) {
      toast.error((err as { message?: string })?.message ?? "Không thể làm mới quyền.");
    } finally {
      setEntering(false);
    }
  };

  const view = applicationView(latest);

  return (
    <section
      id={ORGANIZER_APPLICATION_ANCHOR}
      ref={sectionRef}
      className="bg-slate-900/60 border border-slate-800 rounded-2xl p-6 backdrop-blur scroll-mt-24"
    >
      <h3 className="text-base font-bold text-white flex items-center gap-2 mb-1">
        <Briefcase className="w-4 h-4 text-emerald-400" />
        <span>Đăng ký làm Ban tổ chức</span>
      </h3>
      <p className="text-xs text-slate-400 mb-4">
        Ban tổ chức được tạo sự kiện, bán vé và quản lý check-in. Yêu cầu sẽ được Admin xét duyệt.
      </p>

      {loading ? (
        <div className="flex items-center gap-2 text-xs text-slate-400 py-6">
          <Loader2 className="w-4 h-4 animate-spin text-emerald-400" />
          <span>Đang tải…</span>
        </div>
      ) : loadError ? (
        <div className="flex items-center gap-2 text-xs text-red-400 py-6">
          <AlertCircle className="w-4 h-4" />
          <span>{loadError}</span>
        </div>
      ) : latest && view === "pending" ? (
        <div className="rounded-xl border border-amber-500/30 bg-amber-500/10 p-4 space-y-2">
          <span className="inline-flex items-center gap-1.5 text-xs font-semibold text-amber-400">
            <Clock className="w-3.5 h-3.5" />
            Đang chờ duyệt
          </span>
          <p className="text-sm text-white font-semibold">{latest.organizationName}</p>
          <p className="text-xs text-slate-400">
            Gửi lúc {formatVietnamTime(latest.createdAt)}. Bạn sẽ nhận email khi Admin xử lý xong.
          </p>
        </div>
      ) : latest && view === "approved" ? (
        <div className="rounded-xl border border-emerald-500/30 bg-emerald-500/10 p-4 space-y-3">
          <span className="inline-flex items-center gap-1.5 text-xs font-semibold text-emerald-400">
            <CheckCircle2 className="w-3.5 h-3.5" />
            Đã được duyệt
          </span>
          <p className="text-xs text-slate-300">
            Yêu cầu cho <span className="font-semibold text-white">{latest.organizationName}</span> đã
            được duyệt{latest.reviewedAt ? ` lúc ${formatVietnamTime(latest.reviewedAt)}` : ""}.
          </p>
          <button
            type="button"
            onClick={enterOrganizerArea}
            disabled={entering}
            className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors disabled:opacity-50"
          >
            {entering ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <ArrowRight className="w-3.5 h-3.5" />}
            <span>Vào kênh Ban tổ chức</span>
          </button>
        </div>
      ) : (
        <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
          {view === "revoked" && (
            <div className="rounded-xl border border-amber-500/30 bg-amber-500/10 p-4 text-xs space-y-1">
              <p className="font-semibold text-amber-400">Tài khoản hiện không có vai Ban tổ chức</p>
              <p className="text-slate-300">
                Yêu cầu cho <span className="font-semibold text-white">{latest?.organizationName}</span> từng
                được duyệt nhưng Admin đã đổi vai tài khoản về Khách hàng.
              </p>
              <p className="text-slate-400">Bạn có thể kiểm tra lại thông tin bên dưới và gửi yêu cầu mới.</p>
            </div>
          )}
          {view === "rejected" && latest && (
            <div className="rounded-xl border border-red-500/30 bg-red-500/10 p-4 text-xs space-y-1">
              <p className="font-semibold text-red-400">Yêu cầu trước bị từ chối</p>
              <p className="text-slate-300 whitespace-pre-line">Lý do: {latest.reviewNote}</p>
              <p className="text-slate-400">Bạn có thể chỉnh sửa thông tin bên dưới và gửi lại.</p>
            </div>
          )}

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
            <div className="sm:col-span-2">
              <label htmlFor="org-app-name" className="block text-xs text-slate-400 font-medium mb-1.5">
                Tên tổ chức <span className="text-red-400">*</span>
              </label>
              <input
                id="org-app-name"
                maxLength={150}
                aria-invalid={Boolean(errors.organizationName)}
                {...register("organizationName")}
                className={fieldClass(Boolean(errors.organizationName))}
                placeholder="VD: CLB Âm nhạc HUCE"
              />
              {errors.organizationName && (
                <p role="alert" className="text-xs text-red-400 mt-1">{errors.organizationName.message}</p>
              )}
            </div>
            <div>
              <label htmlFor="org-app-email" className="block text-xs text-slate-400 font-medium mb-1.5">
                Email liên hệ <span className="text-red-400">*</span>
              </label>
              <input
                id="org-app-email"
                type="email"
                maxLength={256}
                autoComplete="email"
                aria-invalid={Boolean(errors.contactEmail)}
                {...register("contactEmail")}
                className={fieldClass(Boolean(errors.contactEmail))}
                placeholder="lienhe@tochuc.vn"
              />
              {errors.contactEmail && (
                <p role="alert" className="text-xs text-red-400 mt-1">{errors.contactEmail.message}</p>
              )}
            </div>
            <div>
              <label htmlFor="org-app-phone" className="block text-xs text-slate-400 font-medium mb-1.5">
                Số điện thoại <span className="text-red-400">*</span>
              </label>
              <input
                id="org-app-phone"
                type="tel"
                inputMode="numeric"
                maxLength={11}
                autoComplete="tel"
                aria-invalid={Boolean(errors.contactPhone)}
                {...register("contactPhone")}
                className={fieldClass(Boolean(errors.contactPhone))}
                placeholder="0912345678"
              />
              {errors.contactPhone && (
                <p role="alert" className="text-xs text-red-400 mt-1">{errors.contactPhone.message}</p>
              )}
            </div>
            <div className="sm:col-span-2">
              <label htmlFor="org-app-description" className="block text-xs text-slate-400 font-medium mb-1.5">
                Mô tả tổ chức <span className="text-red-400">*</span>
              </label>
              <textarea
                id="org-app-description"
                rows={4}
                maxLength={2000}
                aria-invalid={Boolean(errors.description)}
                {...register("description")}
                className={`${fieldClass(Boolean(errors.description))} resize-none`}
                placeholder="Giới thiệu tổ chức, loại sự kiện dự định tổ chức…"
              />
              {errors.description && (
                <p role="alert" className="text-xs text-red-400 mt-1">{errors.description.message}</p>
              )}
            </div>
          </div>

          <div className="flex justify-end">
            <button
              type="submit"
              disabled={isSubmitting}
              className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 text-xs font-bold transition-colors disabled:opacity-50"
            >
              {isSubmitting ? <Loader2 className="w-3.5 h-3.5 animate-spin" /> : <Send className="w-3.5 h-3.5" />}
              <span>{isSubmitting ? "Đang gửi…" : view === "form" ? "Gửi yêu cầu" : "Gửi lại yêu cầu"}</span>
            </button>
          </div>
        </form>
      )}
    </section>
  );
}
