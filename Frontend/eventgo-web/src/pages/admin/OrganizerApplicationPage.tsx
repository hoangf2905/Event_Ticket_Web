import { useCallback, useEffect, useState } from "react";
import {
  AlertCircle,
  Check,
  CheckCircle2,
  ChevronLeft,
  ChevronRight,
  Loader2,
  RefreshCw,
  X,
} from "lucide-react";
import {
  applicantRoleBadge,
  canApprove,
  totalPages,
} from "../../lib/organizerApplications";
import { ApiError } from "../../services/api";
import {
  approveOrganizerApplication,
  getOrganizerApplicationsForReview,
  rejectOrganizerApplication,
} from "../../services/organizerApplicationService";
import type {
  OrganizerApplicationResponse,
  OrganizerApplicationStatus,
} from "../../types";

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

const PAGE_SIZE = 20;

/** UC22 bước 5: Admin xác nhận trước khi duyệt, có thể kèm ghi chú. */
function ApproveModal({
  application,
  onConfirm,
  onCancel,
}: {
  application: OrganizerApplicationResponse;
  onConfirm: (note: string) => void;
  onCancel: () => void;
}) {
  const [note, setNote] = useState("");
  const badge = applicantRoleBadge(application.applicantSystemRoles);
  return (
    <div className="fixed inset-0 z-50 bg-black/70 backdrop-blur-sm flex items-center justify-center p-4">
      <div className="bg-[#151c24] border border-emerald-900/50 rounded-2xl max-w-md w-full p-6 space-y-4 shadow-2xl">
        <h2 className="text-base font-bold text-white">Duyệt yêu cầu Ban tổ chức</h2>
        <p className="text-xs text-slate-400">
          <span className="text-white font-semibold">{application.organizationName}</span>
          {" "}({application.applicantEmail})
          <br />
          Tài khoản sẽ có vai Ban tổ chức và tổ chức được tạo theo thông tin trong yêu cầu.
          {badge && (
            <>
              <br />
              <span className="text-amber-400">
                {badge}: duyệt chỉ cập nhật thông tin tổ chức.
              </span>
            </>
          )}
        </p>
        <textarea
          value={note}
          onChange={(e) => setNote(e.target.value)}
          placeholder="Ghi chú (không bắt buộc)…"
          rows={3}
          maxLength={2000}
          className="w-full bg-slate-900 border border-slate-700 rounded-xl px-3 py-2 text-xs text-white resize-none focus:outline-none focus:border-emerald-500"
        />
        <div className="flex gap-2 justify-end">
          <button
            onClick={onCancel}
            className="px-4 py-2 text-xs rounded-lg bg-slate-800 hover:bg-slate-700 text-white"
          >
            Hủy
          </button>
          <button
            onClick={() => onConfirm(note.trim())}
            className="px-4 py-2 text-xs rounded-lg bg-emerald-500/20 hover:bg-emerald-500/30 text-emerald-400 border border-emerald-500/30 font-semibold"
          >
            Xác nhận duyệt
          </button>
        </div>
      </div>
    </div>
  );
}

function RejectModal({
  application,
  onConfirm,
  onCancel,
}: {
  application: OrganizerApplicationResponse;
  onConfirm: (note: string) => void;
  onCancel: () => void;
}) {
  const [note, setNote] = useState("");
  return (
    <div className="fixed inset-0 z-50 bg-black/70 backdrop-blur-sm flex items-center justify-center p-4">
      <div className="bg-[#151c24] border border-red-900/50 rounded-2xl max-w-md w-full p-6 space-y-4 shadow-2xl">
        <h2 className="text-base font-bold text-white">Từ chối yêu cầu Ban tổ chức</h2>
        <p className="text-xs text-slate-400">
          <span className="text-white font-semibold">{application.organizationName}</span>
          {" "}({application.applicantEmail})
          <br />
          Lý do sẽ được gửi cho người đăng ký để họ bổ sung và gửi lại.
        </p>
        <textarea
          value={note}
          onChange={(e) => setNote(e.target.value)}
          placeholder="Lý do từ chối (bắt buộc)…"
          rows={4}
          maxLength={2000}
          className="w-full bg-slate-900 border border-slate-700 rounded-xl px-3 py-2 text-xs text-white resize-none focus:outline-none focus:border-red-500"
        />
        <div className="flex gap-2 justify-end">
          <button
            onClick={onCancel}
            className="px-4 py-2 text-xs rounded-lg bg-slate-800 hover:bg-slate-700 text-white"
          >
            Hủy
          </button>
          <button
            disabled={!note.trim()}
            onClick={() => onConfirm(note.trim())}
            className="px-4 py-2 text-xs rounded-lg bg-red-500/20 hover:bg-red-500/30 text-red-400 border border-red-500/30 font-semibold disabled:opacity-50"
          >
            Xác nhận từ chối
          </button>
        </div>
      </div>
    </div>
  );
}

/** FR66, UC22 luồng 4C: Admin duyệt hoặc từ chối yêu cầu trở thành Ban tổ chức. */
export const OrganizerApplicationPage = () => {
  const [applications, setApplications] = useState<OrganizerApplicationResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [processingId, setProcessingId] = useState<string | null>(null);
  const [approveTarget, setApproveTarget] = useState<OrganizerApplicationResponse | null>(null);
  const [rejectTarget, setRejectTarget] = useState<OrganizerApplicationResponse | null>(null);
  const [statusFilter, setStatusFilter] = useState<OrganizerApplicationStatus>("Pending");
  const [page, setPage] = useState(1);
  const [totalCount, setTotalCount] = useState(0);
  const [notice, setNotice] = useState<{ type: "success" | "warning"; text: string } | null>(null);

  // NFR10: mỗi lần chỉ tải một trang.
  const loadApplications = useCallback(() => {
    setLoading(true);
    setError(null);
    getOrganizerApplicationsForReview(statusFilter, page, PAGE_SIZE)
      .then((result) => {
        const pages = totalPages(result.totalCount, PAGE_SIZE);
        // Trang hiện tại vừa hết mục (đã duyệt hết) → lùi về trang cuối còn dữ liệu.
        if (result.items.length === 0 && page > pages) {
          setPage(pages);
          return;
        }
        setApplications(result.items);
        setTotalCount(result.totalCount);
      })
      .catch((err) => setError(err?.message ?? "Không thể tải dữ liệu."))
      .finally(() => setLoading(false));
  }, [statusFilter, page]);

  useEffect(() => {
    loadApplications();
  }, [loadApplications]);

  const handleFailure = (err: unknown, fallback: string) => {
    const message = (err as { message?: string })?.message ?? fallback;
    setNotice({ type: "warning", text: message });
    // UC22 ngoại lệ 3: yêu cầu đã được Admin khác xử lý → thông báo và làm mới danh sách.
    if (err instanceof ApiError && (err.status === 409 || err.status === 404)) {
      loadApplications();
    }
  };

  const handleApproveConfirm = async (note: string) => {
    if (!approveTarget) return;
    const application = approveTarget;
    setApproveTarget(null);
    setProcessingId(application.id);
    setNotice(null);
    try {
      await approveOrganizerApplication(application.id, note);
      loadApplications();
      setNotice({
        type: "success",
        text: `Đã duyệt "${application.organizationName}". ${application.applicantName} có vai Ban tổ chức từ lần đăng nhập hoặc làm mới phiên kế tiếp.`,
      });
    } catch (err: unknown) {
      handleFailure(err, "Không thể duyệt yêu cầu.");
    } finally {
      setProcessingId(null);
    }
  };

  const handleRejectConfirm = async (note: string) => {
    if (!rejectTarget) return;
    const target = rejectTarget;
    setRejectTarget(null);
    setProcessingId(target.id);
    setNotice(null);
    try {
      await rejectOrganizerApplication(target.id, note);
      loadApplications();
      setNotice({ type: "success", text: `Đã từ chối "${target.organizationName}".` });
    } catch (err: unknown) {
      handleFailure(err, "Không thể từ chối yêu cầu.");
    } finally {
      setProcessingId(null);
    }
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-col sm:flex-row justify-between items-start sm:items-center gap-4">
        <div>
          <h1 className="text-2xl font-bold text-white">Duyệt Ban tổ chức</h1>
          <p className="text-xs text-slate-400 mt-1">
            Xét duyệt yêu cầu nâng quyền Ban tổ chức của khách hàng
          </p>
        </div>
        <div className="flex items-center gap-2">
          <select
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value as OrganizerApplicationStatus);
              setPage(1);
            }}
            className="bg-slate-900 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white focus:outline-none focus:border-emerald-500"
          >
            <option value="Pending">Chờ duyệt</option>
            <option value="Approved">Đã duyệt</option>
            <option value="Rejected">Bị từ chối</option>
          </select>
          <button
            onClick={loadApplications}
            className="p-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-400 hover:text-white transition-colors"
            title="Làm mới"
          >
            <RefreshCw className="w-4 h-4" />
          </button>
        </div>
      </div>

      {notice && (
        <div
          className={`flex items-center justify-between p-4 rounded-xl text-xs ${
            notice.type === "success"
              ? "bg-emerald-500/10 text-emerald-400 border border-emerald-500/20"
              : "bg-amber-500/10 text-amber-400 border border-amber-500/20"
          }`}
        >
          <div className="flex items-center gap-2">
            {notice.type === "success" ? (
              <CheckCircle2 className="w-4 h-4 shrink-0" />
            ) : (
              <AlertCircle className="w-4 h-4 shrink-0" />
            )}
            <span>{notice.text}</span>
          </div>
          <button
            onClick={() => setNotice(null)}
            className="p-1 hover:opacity-75 transition-opacity"
            title="Đóng"
          >
            <X className="w-4 h-4" />
          </button>
        </div>
      )}

      {loading && (
        <div className="flex items-center justify-center py-12 gap-3 text-slate-400">
          <Loader2 className="w-5 h-5 animate-spin text-emerald-400" />
          <span className="text-sm">Đang tải…</span>
        </div>
      )}

      {error && !loading && (
        <div className="flex items-center justify-center py-12 gap-3 text-red-400">
          <AlertCircle className="w-5 h-5" />
          <span className="text-sm">{error}</span>
        </div>
      )}

      {!loading && !error && (
        <div className="bg-[#0D1217] border border-slate-800 rounded-2xl overflow-hidden">
          {applications.length === 0 ? (
            <div className="p-12 text-center text-slate-500 text-xs">
              Không có yêu cầu nào trong trạng thái này.
            </div>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-left text-xs">
                <thead>
                  <tr className="border-b border-slate-800 text-slate-400 bg-slate-900/60">
                    <th className="py-3.5 px-4 font-semibold">Tổ chức</th>
                    <th className="py-3.5 px-4 font-semibold">Người đăng ký</th>
                    <th className="py-3.5 px-4 font-semibold">Liên hệ</th>
                    <th className="py-3.5 px-4 font-semibold">Mô tả</th>
                    <th className="py-3.5 px-4 font-semibold">Gửi lúc</th>
                    <th className="py-3.5 px-4 font-semibold">Ghi chú duyệt</th>
                    <th className="py-3.5 px-4 font-semibold text-right">
                      {statusFilter === "Pending" ? "Phê duyệt" : "Xử lý lúc"}
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-800/60 text-slate-300">
                  {applications.map((a) => (
                    <tr key={a.id} className="hover:bg-slate-800/30 align-top">
                      <td className="py-3.5 px-4 font-bold text-white">{a.organizationName}</td>
                      <td className="py-3.5 px-4">
                        <p className="font-medium text-white">{a.applicantName}</p>
                        <p className="text-slate-500 text-[10px]">{a.applicantEmail}</p>
                        {applicantRoleBadge(a.applicantSystemRoles) && (
                          <span className="inline-block mt-1 px-1.5 py-0.5 rounded bg-amber-500/10 text-amber-400 border border-amber-500/20 text-[10px]">
                            {applicantRoleBadge(a.applicantSystemRoles)}
                          </span>
                        )}
                      </td>
                      <td className="py-3.5 px-4">
                        <p>{a.contactEmail}</p>
                        <p className="text-slate-500 text-[10px]">{a.contactPhone}</p>
                      </td>
                      <td className="py-3.5 px-4">
                        <p className="max-w-[260px] whitespace-pre-line line-clamp-4" title={a.description}>
                          {a.description}
                        </p>
                      </td>
                      <td className="py-3.5 px-4 whitespace-nowrap">{formatVietnamTime(a.createdAt)}</td>
                      <td className="py-3.5 px-4">
                        {a.reviewNote ? (
                          <span className="text-amber-400 text-[10px] max-w-[160px] block" title={a.reviewNote}>
                            {a.reviewNote}
                          </span>
                        ) : (
                          <span className="text-slate-600">—</span>
                        )}
                      </td>
                      <td className="py-3.5 px-4 text-right space-x-2 whitespace-nowrap">
                        {a.status === "Pending" ? (
                          <>
                            <button
                              disabled={processingId === a.id || !canApprove(a)}
                              onClick={() => setApproveTarget(a)}
                              title={
                                canApprove(a)
                                  ? undefined
                                  : "Tài khoản Admin không nhận vai Ban tổ chức (mỗi tài khoản một vai). Hãy từ chối kèm lý do."
                              }
                              className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-emerald-500/10 text-emerald-400 hover:bg-emerald-500/20 border border-emerald-500/20 text-xs font-semibold disabled:opacity-50"
                            >
                              {processingId === a.id ? (
                                <Loader2 className="w-3.5 h-3.5 animate-spin" />
                              ) : (
                                <Check className="w-3.5 h-3.5" />
                              )}
                              Duyệt
                            </button>
                            <button
                              disabled={processingId === a.id}
                              onClick={() => setRejectTarget(a)}
                              className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-red-500/10 text-red-400 hover:bg-red-500/20 border border-red-500/20 text-xs font-semibold disabled:opacity-50"
                            >
                              <X className="w-3.5 h-3.5" /> Từ chối
                            </button>
                          </>
                        ) : (
                          <span className="text-slate-400">
                            {a.reviewedAt ? formatVietnamTime(a.reviewedAt) : "—"}
                          </span>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          {totalCount > PAGE_SIZE && (
            <div className="flex items-center justify-between px-4 py-3 border-t border-slate-800 text-xs text-slate-400">
              <span>
                Trang {page}/{totalPages(totalCount, PAGE_SIZE)} · {totalCount} yêu cầu
              </span>
              <div className="flex gap-2">
                <button
                  disabled={page <= 1}
                  onClick={() => setPage((p) => p - 1)}
                  className="p-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 disabled:opacity-40"
                  title="Trang trước"
                >
                  <ChevronLeft className="w-4 h-4" />
                </button>
                <button
                  disabled={page >= totalPages(totalCount, PAGE_SIZE)}
                  onClick={() => setPage((p) => p + 1)}
                  className="p-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 disabled:opacity-40"
                  title="Trang sau"
                >
                  <ChevronRight className="w-4 h-4" />
                </button>
              </div>
            </div>
          )}
        </div>
      )}

      {approveTarget && (
        <ApproveModal
          application={approveTarget}
          onConfirm={handleApproveConfirm}
          onCancel={() => setApproveTarget(null)}
        />
      )}

      {rejectTarget && (
        <RejectModal
          application={rejectTarget}
          onConfirm={handleRejectConfirm}
          onCancel={() => setRejectTarget(null)}
        />
      )}
    </div>
  );
};
