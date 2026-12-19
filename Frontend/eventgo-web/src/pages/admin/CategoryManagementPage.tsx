import { useState, useEffect, useCallback, useMemo, type FormEvent } from "react";
import { toast } from "sonner";
import {
  Tags,
  Plus,
  Pencil,
  Eye,
  EyeOff,
  Loader2,
  AlertCircle,
  CheckCircle2,
  RefreshCw,
  Search,
  X,
} from "lucide-react";
import {
  getAdminEventCategories,
  createEventCategory,
  updateEventCategory,
  updateEventCategoryStatus,
} from "../../services/adminService";
import type { EventCategoryResponse } from "../../types";

const SLUG_PATTERN = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
const SLUG_RULE_MESSAGE =
  "Slug chỉ gồm chữ thường không dấu, chữ số và dấu gạch ngang (vd: hoi-thao-workshop).";

type StatusFilter = "all" | "active" | "inactive";

function sortByName(items: EventCategoryResponse[]): EventCategoryResponse[] {
  return [...items].sort((a, b) => a.name.localeCompare(b.name, "vi"));
}

function CategoryModal({
  editing,
  onSaved,
  onClose,
}: {
  editing: EventCategoryResponse | null;
  onSaved: (category: EventCategoryResponse, isEdit: boolean) => void;
  onClose: () => void;
}) {
  const isEdit = editing !== null;
  const [name, setName] = useState(editing?.name ?? "");
  const [slug, setSlug] = useState(editing?.slug ?? "");
  const [description, setDescription] = useState(editing?.description ?? "");
  const [submitting, setSubmitting] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [fieldErrors, setFieldErrors] = useState<{
    name?: string;
    slug?: string;
    description?: string;
  }>({});

  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape" && !submitting) {
        onClose();
      }
    };
    window.addEventListener("keydown", handleKeyDown);
    return () => window.removeEventListener("keydown", handleKeyDown);
  }, [onClose, submitting]);

  const validate = (): boolean => {
    const next: { name?: string; slug?: string; description?: string } = {};
    const trimmedName = name.trim();
    const trimmedSlug = slug.trim();
    const trimmedDescription = description.trim();

    if (trimmedName.length < 2 || trimmedName.length > 100) {
      next.name = "Tên danh mục phải có từ 2 đến 100 ký tự.";
    }

    if (isEdit) {
      if (!trimmedSlug) {
        next.slug = "Vui lòng nhập slug.";
      } else if (trimmedSlug.length > 150) {
        next.slug = "Slug không được vượt quá 150 ký tự.";
      } else if (!SLUG_PATTERN.test(trimmedSlug)) {
        next.slug = SLUG_RULE_MESSAGE;
      }
    } else if (trimmedSlug) {
      if (trimmedSlug.length > 150) {
        next.slug = "Slug không được vượt quá 150 ký tự.";
      } else if (!SLUG_PATTERN.test(trimmedSlug)) {
        next.slug = SLUG_RULE_MESSAGE;
      }
    }

    if (trimmedDescription.length > 1000) {
      next.description = "Mô tả không được vượt quá 1000 ký tự.";
    }

    setFieldErrors(next);
    return Object.keys(next).length === 0;
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setFormError(null);
    if (!validate()) return;

    setSubmitting(true);
    try {
      const saved = isEdit
        ? await updateEventCategory(editing.id, {
            name,
            slug,
            description,
          })
        : await createEventCategory({
            name,
            slug,
            description,
          });
      onSaved(saved, isEdit);
    } catch (err: unknown) {
      setFormError(
        (err as { message?: string })?.message ??
          (isEdit
            ? "Không thể cập nhật danh mục."
            : "Không thể tạo danh mục mới."),
      );
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div
      className="fixed inset-0 z-50 bg-black/70 backdrop-blur-sm flex items-center justify-center p-4"
      onClick={() => {
        if (!submitting) onClose();
      }}
    >
      <div
        className="bg-[#151c24] border border-slate-700/80 rounded-2xl max-w-lg w-full p-6 space-y-5 shadow-2xl"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="flex items-start justify-between gap-3">
          <div>
            <h2 className="text-base font-bold text-white">
              {isEdit ? "Chỉnh sửa danh mục" : "Thêm danh mục mới"}
            </h2>
            <p className="text-xs text-slate-400 mt-1">
              {isEdit
                ? "Cập nhật tên, slug và mô tả hiển thị của danh mục."
                : "Tạo danh mục mới để phân loại sự kiện trên EventGO."}
            </p>
          </div>
          <button
            type="button"
            onClick={onClose}
            disabled={submitting}
            className="p-1 text-slate-400 hover:text-white transition-colors disabled:opacity-50"
            title="Đóng"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        <form onSubmit={handleSubmit} noValidate className="space-y-4">
          <div className="space-y-1.5">
            <label
              htmlFor="category-name"
              className="block text-xs font-medium text-slate-300"
            >
              Tên danh mục <span className="text-red-400">*</span>
            </label>
            <input
              id="category-name"
              type="text"
              value={name}
              onChange={(e) => setName(e.target.value)}
              maxLength={100}
              disabled={submitting}
              placeholder="Ví dụ: Âm nhạc, Hội thảo, Thể thao…"
              className={`w-full bg-slate-900 border rounded-xl px-3 py-2 text-xs text-white focus:outline-none disabled:opacity-50 ${
                fieldErrors.name
                  ? "border-red-500 focus:border-red-500"
                  : "border-slate-700 focus:border-red-400"
              }`}
            />
            {fieldErrors.name && (
              <p className="text-[11px] text-red-400">{fieldErrors.name}</p>
            )}
          </div>

          <div className="space-y-1.5">
            <label
              htmlFor="category-slug"
              className="block text-xs font-medium text-slate-300"
            >
              Slug {isEdit && <span className="text-red-400">*</span>}
            </label>
            <input
              id="category-slug"
              type="text"
              value={slug}
              onChange={(e) => setSlug(e.target.value)}
              maxLength={150}
              disabled={submitting}
              placeholder={
                isEdit
                  ? "vd: am-nhac"
                  : "Để trống để tự tạo từ tên (vd: am-nhac)"
              }
              className={`w-full bg-slate-900 border rounded-xl px-3 py-2 text-xs text-white font-mono focus:outline-none disabled:opacity-50 ${
                fieldErrors.slug
                  ? "border-red-500 focus:border-red-500"
                  : "border-slate-700 focus:border-red-400"
              }`}
            />
            {fieldErrors.slug ? (
              <p className="text-[11px] text-red-400">{fieldErrors.slug}</p>
            ) : (
              <p className="text-[11px] text-slate-500">
                {isEdit
                  ? SLUG_RULE_MESSAGE
                  : "Bỏ trống hệ thống sẽ tự sinh slug từ tên danh mục."}
              </p>
            )}
          </div>

          <div className="space-y-1.5">
            <label
              htmlFor="category-description"
              className="block text-xs font-medium text-slate-300"
            >
              Mô tả
            </label>
            <textarea
              id="category-description"
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              rows={3}
              maxLength={1000}
              disabled={submitting}
              placeholder="Mô tả ngắn về danh mục (không bắt buộc)…"
              className={`w-full bg-slate-900 border rounded-xl px-3 py-2 text-xs text-white resize-none focus:outline-none disabled:opacity-50 ${
                fieldErrors.description
                  ? "border-red-500 focus:border-red-500"
                  : "border-slate-700 focus:border-red-400"
              }`}
            />
            <div className="flex justify-between items-center gap-2">
              {fieldErrors.description ? (
                <p className="text-[11px] text-red-400">
                  {fieldErrors.description}
                </p>
              ) : (
                <span />
              )}
              <p className="text-[11px] text-slate-500">
                {description.length}/1000
              </p>
            </div>
          </div>

          {formError && (
            <div className="flex items-start gap-2 p-3 rounded-xl bg-red-500/10 border border-red-500/20 text-xs text-red-400 whitespace-pre-line">
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
              <span>{formError}</span>
            </div>
          )}

          <div className="flex justify-end gap-2 pt-1">
            <button
              type="button"
              onClick={onClose}
              disabled={submitting}
              className="px-4 py-2 text-xs rounded-lg bg-slate-800 hover:bg-slate-700 text-white transition-colors disabled:opacity-50"
            >
              Hủy
            </button>
            <button
              type="submit"
              disabled={submitting}
              className="inline-flex items-center gap-1.5 px-4 py-2 text-xs rounded-lg bg-red-500 hover:bg-red-400 text-white font-semibold transition-colors disabled:opacity-50"
            >
              {submitting && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
              <span>
                {submitting
                  ? "Đang lưu…"
                  : isEdit
                    ? "Lưu thay đổi"
                    : "Tạo danh mục"}
              </span>
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}

export const CategoryManagementPage = () => {
  const [categories, setCategories] = useState<EventCategoryResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [searchQuery, setSearchQuery] = useState("");
  const [statusFilter, setStatusFilter] = useState<StatusFilter>("all");
  const [togglingId, setTogglingId] = useState<string | null>(null);
  const [modalState, setModalState] = useState<{
    open: boolean;
    editing: EventCategoryResponse | null;
  }>({ open: false, editing: null });
  const [actionMessage, setActionMessage] = useState<{
    type: "success" | "error";
    text: string;
  } | null>(null);

  const loadCategories = useCallback(() => {
    setLoading(true);
    setError(null);
    getAdminEventCategories()
      .then((data) => setCategories(sortByName(data)))
      .catch((err: unknown) =>
        setError(
          (err as { message?: string })?.message ??
            "Không thể tải danh sách danh mục.",
        ),
      )
      .finally(() => setLoading(false));
  }, []);

  useEffect(() => {
    loadCategories();
  }, [loadCategories]);

  const counts = useMemo(() => {
    const active = categories.filter((c) => c.isActive).length;
    return {
      all: categories.length,
      active,
      inactive: categories.length - active,
    };
  }, [categories]);

  const filteredCategories = useMemo(() => {
    const q = searchQuery.trim().toLowerCase();
    return categories.filter((cat) => {
      if (statusFilter === "active" && !cat.isActive) return false;
      if (statusFilter === "inactive" && cat.isActive) return false;
      if (!q) return true;
      return (
        cat.name.toLowerCase().includes(q) ||
        cat.slug.toLowerCase().includes(q) ||
        cat.description.toLowerCase().includes(q)
      );
    });
  }, [categories, searchQuery, statusFilter]);

  const handleSaved = (saved: EventCategoryResponse, isEdit: boolean) => {
    setCategories((prev) =>
      sortByName(
        isEdit
          ? prev.map((item) => (item.id === saved.id ? saved : item))
          : [...prev, saved],
      ),
    );
    setModalState({ open: false, editing: null });
    const text = isEdit
      ? `Đã cập nhật danh mục "${saved.name}".`
      : `Đã tạo danh mục "${saved.name}".`;
    setActionMessage({ type: "success", text });
    toast.success(text);
  };

  const handleToggleStatus = async (cat: EventCategoryResponse) => {
    const nextActive = !cat.isActive;
    setTogglingId(cat.id);
    setActionMessage(null);
    try {
      const updated = await updateEventCategoryStatus(cat.id, nextActive);
      setCategories((prev) =>
        sortByName(prev.map((item) => (item.id === cat.id ? updated : item))),
      );
      const text = nextActive
        ? `Đã hiện danh mục "${cat.name}".`
        : `Đã ẩn danh mục "${cat.name}".`;
      setActionMessage({ type: "success", text });
      toast.success(text);
    } catch (err: unknown) {
      const msg =
        (err as { message?: string })?.message ??
        "Không thể thay đổi trạng thái danh mục.";
      setActionMessage({ type: "error", text: msg });
      toast.error(msg);
    } finally {
      setTogglingId(null);
    }
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-col sm:flex-row justify-between items-start sm:items-center gap-4">
        <div>
          <h1 className="text-2xl font-bold text-white flex items-center gap-2">
            <Tags className="w-6 h-6 text-red-400" />
            Quản lý danh mục sự kiện
          </h1>
          <p className="text-xs text-slate-400 mt-1">
            Xem tất cả danh mục, tạo mới, chỉnh sửa và bật/tắt hiển thị trên hệ
            thống
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={loadCategories}
            className="p-2 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-400 hover:text-white transition-colors"
            title="Làm mới"
          >
            <RefreshCw className="w-4 h-4" />
          </button>
          <button
            type="button"
            onClick={() => setModalState({ open: true, editing: null })}
            className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl bg-red-500 hover:bg-red-400 text-white text-xs font-bold transition-colors"
          >
            <Plus className="w-4 h-4" />
            <span>Thêm danh mục</span>
          </button>
        </div>
      </div>

      {/* Filters */}
      <div className="flex flex-col sm:flex-row justify-between items-stretch sm:items-center gap-3">
        <div className="inline-flex items-center gap-1.5 p-1 rounded-xl bg-[#0D1217] border border-slate-800">
          {(
            [
              { id: "all", label: `Tất cả (${counts.all})` },
              { id: "active", label: `Đang hoạt động (${counts.active})` },
              { id: "inactive", label: `Đã ẩn (${counts.inactive})` },
            ] as const
          ).map((tab) => (
            <button
              key={tab.id}
              type="button"
              onClick={() => setStatusFilter(tab.id)}
              className={`px-3 py-1.5 rounded-lg text-xs font-medium transition-colors ${
                statusFilter === tab.id
                  ? "bg-red-500/15 text-red-400 border border-red-500/30"
                  : "text-slate-400 hover:text-white border border-transparent"
              }`}
            >
              {tab.label}
            </button>
          ))}
        </div>

        <div className="relative sm:w-72">
          <Search className="w-4 h-4 text-slate-500 absolute left-3 top-1/2 -translate-y-1/2" />
          <input
            type="text"
            value={searchQuery}
            onChange={(e) => setSearchQuery(e.target.value)}
            placeholder="Tìm theo tên hoặc slug…"
            className="w-full bg-[#0D1217] border border-slate-800 rounded-xl pl-9 pr-3 py-2 text-xs text-white placeholder:text-slate-500 focus:outline-none focus:border-red-400"
          />
        </div>
      </div>

      {actionMessage && (
        <div
          role={actionMessage.type === "error" ? "alert" : "status"}
          className={`flex items-start justify-between gap-3 p-4 rounded-xl text-xs whitespace-pre-line ${
            actionMessage.type === "success"
              ? "bg-emerald-500/10 text-emerald-400 border border-emerald-500/20"
              : "bg-red-500/10 text-red-400 border border-red-500/20"
          }`}
        >
          <div className="flex items-start gap-2">
            {actionMessage.type === "success" ? (
              <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5" />
            ) : (
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
            )}
            <span>{actionMessage.text}</span>
          </div>
          <button
            type="button"
            onClick={() => setActionMessage(null)}
            className="p-0.5 hover:opacity-75 transition-opacity shrink-0"
            title="Đóng"
          >
            <X className="w-4 h-4" />
          </button>
        </div>
      )}

      {loading && (
        <div className="flex items-center justify-center py-12 gap-3 text-slate-400">
          <Loader2 className="w-5 h-5 animate-spin text-red-400" />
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
          {filteredCategories.length === 0 ? (
            <div className="p-12 text-center text-slate-500 text-xs">
              {categories.length === 0
                ? "Chưa có danh mục sự kiện nào."
                : "Không tìm thấy danh mục phù hợp với bộ lọc."}
            </div>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-left text-xs">
                <thead>
                  <tr className="border-b border-slate-800 text-slate-400 bg-slate-900/60">
                    <th className="py-3.5 px-4 font-semibold">Tên danh mục</th>
                    <th className="py-3.5 px-4 font-semibold">Slug</th>
                    <th className="py-3.5 px-4 font-semibold">Mô tả</th>
                    <th className="py-3.5 px-4 font-semibold">Trạng thái</th>
                    <th className="py-3.5 px-4 font-semibold text-right">
                      Thao tác
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-800/60 text-slate-300">
                  {filteredCategories.map((cat) => (
                    <tr
                      key={cat.id}
                      className={`hover:bg-slate-800/30 ${
                        !cat.isActive ? "opacity-75" : ""
                      }`}
                    >
                      <td className="py-3.5 px-4 font-bold text-white whitespace-nowrap">
                        {cat.name}
                      </td>
                      <td className="py-3.5 px-4 font-mono text-slate-400 whitespace-nowrap">
                        {cat.slug}
                      </td>
                      <td className="py-3.5 px-4 max-w-xs">
                        {cat.description ? (
                          <p
                            className="text-slate-300 truncate"
                            title={cat.description}
                          >
                            {cat.description}
                          </p>
                        ) : (
                          <span className="text-slate-600">—</span>
                        )}
                      </td>
                      <td className="py-3.5 px-4 whitespace-nowrap">
                        <span
                          className={`px-2.5 py-0.5 rounded-full text-[10px] font-bold border ${
                            cat.isActive
                              ? "bg-emerald-500/10 text-emerald-400 border-emerald-500/20"
                              : "bg-slate-800 text-slate-400 border-slate-700"
                          }`}
                        >
                          {cat.isActive ? "Đang hoạt động" : "Đã ẩn"}
                        </span>
                      </td>
                      <td className="py-3.5 px-4 text-right whitespace-nowrap">
                        <div className="inline-flex items-center justify-end gap-2">
                          <button
                            type="button"
                            onClick={() =>
                              setModalState({ open: true, editing: cat })
                            }
                            disabled={togglingId === cat.id}
                            className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-200 text-xs font-medium transition-colors disabled:opacity-50"
                            title="Chỉnh sửa danh mục"
                          >
                            <Pencil className="w-3.5 h-3.5" />
                            <span>Sửa</span>
                          </button>
                          <button
                            type="button"
                            onClick={() => handleToggleStatus(cat)}
                            disabled={togglingId === cat.id}
                            className={`inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg border text-xs font-semibold transition-colors disabled:opacity-50 ${
                              cat.isActive
                                ? "bg-amber-500/10 hover:bg-amber-500/20 text-amber-400 border-amber-500/20"
                                : "bg-emerald-500/10 hover:bg-emerald-500/20 text-emerald-400 border-emerald-500/20"
                            }`}
                            title={
                              cat.isActive ? "Ẩn danh mục" : "Hiện danh mục"
                            }
                          >
                            {togglingId === cat.id ? (
                              <Loader2 className="w-3.5 h-3.5 animate-spin" />
                            ) : cat.isActive ? (
                              <EyeOff className="w-3.5 h-3.5" />
                            ) : (
                              <Eye className="w-3.5 h-3.5" />
                            )}
                            <span>{cat.isActive ? "Ẩn" : "Hiện"}</span>
                          </button>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}

      {modalState.open && (
        <CategoryModal
          editing={modalState.editing}
          onSaved={handleSaved}
          onClose={() => setModalState({ open: false, editing: null })}
        />
      )}
    </div>
  );
};
