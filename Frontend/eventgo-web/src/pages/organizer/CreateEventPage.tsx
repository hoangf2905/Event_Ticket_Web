import { useState, useEffect, useRef } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import {
  Calendar,
  MapPin,
  Ticket,
  Plus,
  Trash2,
  Clock,
  Building2,
  Sparkles,
  ArrowLeft,
  CheckCircle2,
  AlertCircle,
  Loader2,
  Globe,
  FileText,
  ImagePlus,
  X,
  ChevronLeft,
  ChevronRight,
  Images,
} from "lucide-react";
import {
  getEventCategories,
  createEvent,
  getMyEvents,
  updateEvent,
  submitEvent,
} from "../../services/eventService";
import {
  uploadEventImage,
  uploadEventImagesBatch,
  validateImageFile,
  MAX_DETAIL_IMAGES,
} from "../../services/fileService";
import { getMyOrganizations } from "../../services/organizationService";
import type {
  EventCategoryResponse,
  EventImageRequest,
  EventImageResponse,
  ManagedEventResponse,
  TicketTypeRequest,
} from "../../types";

// FR17: các trạng thái BTC được sửa (khớp EventStatusTransitions.IsEditable).
const EDITABLE_STATUSES = new Set(["Draft", "Rejected", "Published", "Paused"]);

/** ISO (UTC) → giá trị cho input datetime-local theo giờ máy. */
function toLocalInput(iso: string): string {
  const d = new Date(iso);
  return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
}

interface LocalImageItem {
  id: string;
  file: File;
  previewUrl: string;
  caption: string;
}

function formatFileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

interface TicketTierForm {
  name: string;
  price: number;
  totalQuantity: number;
  maxQuantityPerOrder: number;
  saleStartsAt: string;
  saleEndsAt: string;
}

export const CreateEventPage = () => {
  const navigate = useNavigate();

  // Chế độ sửa (FR17, UC14 3A/3D): /organizer/create-event?editId=...
  const [searchParams] = useSearchParams();
  const editId = searchParams.get("editId");
  const isEdit = !!editId;
  const [editingEvent, setEditingEvent] = useState<ManagedEventResponse | null>(null);
  const [loadingEdit, setLoadingEdit] = useState(isEdit);
  const [existingCover, setExistingCover] = useState<{ fileId: string; url: string } | null>(null);
  const [existingDetailImages, setExistingDetailImages] = useState<EventImageResponse[]>([]);
  const [savedEvent, setSavedEvent] = useState<ManagedEventResponse | null>(null);
  const submitAfterSaveRef = useRef(false);
  const canEdit = !isEdit || (!!editingEvent && EDITABLE_STATUSES.has(editingEvent.status));
  // Sự kiện đang bán: sửa thông tin quan trọng thì về Chờ duyệt (FR17, BR02).
  const isPublicEdit =
    editingEvent?.status === "Published" || editingEvent?.status === "Paused";
  // Từng xuất bản thì có thể đã bán vé: hạng vé chỉnh riêng (server trả TICKET_TYPES_LOCKED).
  const ticketTypesLocked = !!editingEvent && (isPublicEdit || !!editingEvent.publishedAt);
  const canSubmitForReview =
    editingEvent?.status === "Draft" || editingEvent?.status === "Rejected";

  // Categories state
  const [categories, setCategories] = useState<EventCategoryResponse[]>([]);
  const [loadingCategories, setLoadingCategories] = useState(true);

  // Form states
  const [title, setTitle] = useState("");
  const [categoryId, setCategoryId] = useState("");
  const [organizerName, setOrganizerName] = useState("");
  const [organizerInfo, setOrganizerInfo] = useState("");
  // FR13, UC14: sự kiện thuộc tổ chức cá nhân tạo khi Admin duyệt yêu cầu BTC.
  // Đã có thì chỉ hiển thị tên, không nhập lại; chưa có (tài khoản BTC cũ) thì nhập như trước.
  const [personalOrganizationName, setPersonalOrganizationName] = useState<string | null>(null);
  const [addressType, setAddressType] = useState<"Offline" | "Online">("Offline");
  const [venueName, setVenueName] = useState("");
  const [city, setCity] = useState("TP. Hồ Chí Minh");
  const [address, setAddress] = useState("");
  const [onlineLink, setOnlineLink] = useState("");
  const [startsAt, setStartsAt] = useState("");
  const [endsAt, setEndsAt] = useState("");
  const [description, setDescription] = useState("");

  // Event images state (Cover: max 1 image, Details: multiple images)
  const [coverImage, setCoverImage] = useState<{
    file: File;
    previewUrl: string;
  } | null>(null);
  const [coverDragOver, setCoverDragOver] = useState(false);
  const [detailImages, setDetailImages] = useState<LocalImageItem[]>([]);
  const [detailDragOver, setDetailDragOver] = useState(false);
  const coverInputRef = useRef<HTMLInputElement | null>(null);
  const detailInputRef = useRef<HTMLInputElement | null>(null);
  const previewUrlsRef = useRef<string[]>([]);

  // Ticket tiers state
  const [ticketTypes, setTicketTypes] = useState<TicketTierForm[]>([
    {
      name: "Vé tiêu chuẩn (Standard)",
      price: 0,
      totalQuantity: 100,
      maxQuantityPerOrder: 5,
      saleStartsAt: "",
      saleEndsAt: "",
    },
  ]);

  // Submission states
  const [submitting, setSubmitting] = useState(false);
  const [submitStage, setSubmitStage] = useState("Đang gửi sự kiện lên hệ thống...");
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [isSuccess, setIsSuccess] = useState(false);

  useEffect(() => {
    const urls = [
      ...(coverImage ? [coverImage.previewUrl] : []),
      ...detailImages.map((img) => img.previewUrl),
    ];
    previewUrlsRef.current = urls;
  }, [coverImage, detailImages]);

  useEffect(() => {
    if (isEdit) return;
    let cancelled = false;
    getMyOrganizations()
      .then((organizations) => {
        if (cancelled) return;
        const personal = organizations.find((organization) => organization.isPersonal);
        setPersonalOrganizationName(personal?.name ?? null);
      })
      // Không tải được thì vẫn cho nhập tên Ban tổ chức như cũ.
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, [isEdit]);

  useEffect(() => {
    return () => {
      for (const url of previewUrlsRef.current) {
        URL.revokeObjectURL(url);
      }
    };
  }, []);

  useEffect(() => {
    getEventCategories()
      .then((data) => {
        setCategories(data);
        if (data.length > 0 && !editId) {
          setCategoryId(data[0].id);
        }
      })
      .catch(() => {
        // Fallback default categories if server offline
        setCategories([
          { id: "am-nhac", name: "Âm nhạc", slug: "am-nhac", description: "", isActive: true },
          { id: "the-thao", name: "Thể thao", slug: "the-thao", description: "", isActive: true },
          { id: "hoi-thao", name: "Hội thảo", slug: "hoi-thao", description: "", isActive: true },
          { id: "nghe-thuat", name: "Sân khấu & Nghệ thuật", slug: "san-khau", description: "", isActive: true },
        ]);
      })
      .finally(() => setLoadingCategories(false));
  }, [editId]);

  // Tải sự kiện cần sửa và điền sẵn vào form.
  useEffect(() => {
    if (!editId) return;
    getMyEvents()
      .then((events) => {
        const ev = events.find((item) => item.id === editId);
        if (!ev) {
          setErrorMsg("Không tìm thấy sự kiện hoặc bạn không có quyền sửa sự kiện này.");
          return;
        }
        setEditingEvent(ev);
        if (!EDITABLE_STATUSES.has(ev.status)) {
          setErrorMsg(
            "Sự kiện đang chờ duyệt, bị ẩn, đã hủy hoặc đã kết thúc nên không sửa được.",
          );
        }
        setTitle(ev.title);
        setCategoryId(ev.categoryId);
        setDescription(ev.description);
        if (ev.city === "Online") {
          setAddressType("Online");
          setOnlineLink(ev.address);
        } else {
          setAddressType("Offline");
          setVenueName(ev.venueName);
          setAddress(ev.address);
          setCity(ev.city);
        }
        setStartsAt(toLocalInput(ev.startsAt));
        setEndsAt(toLocalInput(ev.endsAt));
        setExistingCover(
          ev.coverImageFileId && ev.coverImageUrl
            ? { fileId: ev.coverImageFileId, url: ev.coverImageUrl }
            : null,
        );
        setExistingDetailImages(
          [...(ev.detailImages ?? [])].sort((a, b) => a.displayOrder - b.displayOrder),
        );
        if (ev.ticketTypes.length > 0) {
          setTicketTypes(
            ev.ticketTypes.map((t) => ({
              name: t.name,
              price: t.price,
              totalQuantity: t.totalQuantity,
              maxQuantityPerOrder: t.maxQuantityPerOrder,
              saleStartsAt: toLocalInput(t.saleStartsAt),
              saleEndsAt: toLocalInput(t.saleEndsAt),
            })),
          );
        }
      })
      .catch(() => setErrorMsg("Không tải được sự kiện cần sửa. Vui lòng thử lại."))
      .finally(() => setLoadingEdit(false));
  }, [editId]);

  // Set default sale dates whenever event dates change
  useEffect(() => {
    if (startsAt && endsAt) {
      setTicketTypes((prev) =>
        prev.map((t) => ({
          ...t,
          saleStartsAt: t.saleStartsAt || new Date().toISOString().slice(0, 16),
          saleEndsAt: t.saleEndsAt || endsAt,
        }))
      );
    }
  }, [startsAt, endsAt]);

  const handleAddTicketTier = () => {
    setTicketTypes((prev) => [
      ...prev,
      {
        name: `Hạng vé ${prev.length + 1}`,
        price: 150000,
        totalQuantity: 50,
        maxQuantityPerOrder: 4,
        saleStartsAt: startsAt ? new Date().toISOString().slice(0, 16) : "",
        saleEndsAt: endsAt || "",
      },
    ]);
  };

  const handleRemoveTicketTier = (index: number) => {
    if (ticketTypes.length <= 1) {
      alert("Sự kiện cần tối thiểu 1 hạng vé mở bán.");
      return;
    }
    setTicketTypes((prev) => prev.filter((_, i) => i !== index));
  };

  const handleUpdateTicketTier = (index: number, field: keyof TicketTierForm, value: unknown) => {
    setTicketTypes((prev) =>
      prev.map((tier, i) => (i === index ? { ...tier, [field]: value } : tier))
    );
  };

  const handleSelectCoverFiles = (files: FileList | null) => {
    if (!files || files.length === 0) return;
    if (files.length > 1) {
      setErrorMsg("Ảnh bìa sự kiện chỉ được phép đăng tối đa 1 ảnh.");
      return;
    }

    const file = files[0];
    const validationError = validateImageFile(file);
    if (validationError) {
      setErrorMsg(validationError);
      return;
    }

    setErrorMsg(null);
    if (coverImage) {
      URL.revokeObjectURL(coverImage.previewUrl);
    }
    setCoverImage({
      file,
      previewUrl: URL.createObjectURL(file),
    });
  };

  const handleRemoveCoverImage = () => {
    if (coverImage) {
      URL.revokeObjectURL(coverImage.previewUrl);
    }
    setCoverImage(null);
    if (coverInputRef.current) {
      coverInputRef.current.value = "";
    }
  };

  const handleAddDetailFiles = (files: FileList | null) => {
    if (!files || files.length === 0) return;

    const remaining = MAX_DETAIL_IMAGES - existingDetailImages.length - detailImages.length;
    if (remaining <= 0) {
      setErrorMsg(`Chỉ được đăng tối đa ${MAX_DETAIL_IMAGES} ảnh chi tiết sự kiện.`);
      return;
    }

    const incoming = Array.from(files);
    const errors: string[] = [];
    const accepted: LocalImageItem[] = [];

    for (const file of incoming.slice(0, remaining)) {
      const validationError = validateImageFile(file);
      if (validationError) {
        errors.push(validationError);
        continue;
      }
      accepted.push({
        id: `${Date.now()}-${Math.random().toString(36).slice(2, 9)}`,
        file,
        previewUrl: URL.createObjectURL(file),
        caption: "",
      });
    }

    if (incoming.length > remaining) {
      errors.push(`Đã đạt giới hạn ${MAX_DETAIL_IMAGES} ảnh chi tiết; các ảnh dư đã được bỏ qua.`);
    }

    if (errors.length > 0) {
      setErrorMsg(errors[0]);
    } else {
      setErrorMsg(null);
    }

    if (accepted.length > 0) {
      setDetailImages((prev) => [...prev, ...accepted]);
    }

    if (detailInputRef.current) {
      detailInputRef.current.value = "";
    }
  };

  const handleRemoveDetailImage = (id: string) => {
    setDetailImages((prev) => {
      const target = prev.find((item) => item.id === id);
      if (target) {
        URL.revokeObjectURL(target.previewUrl);
      }
      return prev.filter((item) => item.id !== id);
    });
  };

  const handleUpdateDetailCaption = (id: string, caption: string) => {
    setDetailImages((prev) =>
      prev.map((item) => (item.id === id ? { ...item, caption } : item))
    );
  };

  const handleMoveDetailImage = (index: number, direction: -1 | 1) => {
    const targetIndex = index + direction;
    if (targetIndex < 0 || targetIndex >= detailImages.length) return;
    setDetailImages((prev) => {
      const next = [...prev];
      const [moved] = next.splice(index, 1);
      next.splice(targetIndex, 0, moved);
      return next;
    });
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMsg(null);

    // Basic Validations
    if (!title.trim()) {
      setErrorMsg("Vui lòng nhập tên sự kiện.");
      return;
    }
    if (!categoryId) {
      setErrorMsg("Vui lòng chọn thể loại sự kiện.");
      return;
    }
    if (!startsAt || !endsAt) {
      setErrorMsg("Vui lòng chọn đầy đủ thời gian bắt đầu và kết thúc sự kiện.");
      return;
    }
    if (new Date(startsAt) >= new Date(endsAt)) {
      setErrorMsg("Thời gian kết thúc phải diễn ra sau thời gian bắt đầu.");
      return;
    }
    if (addressType === "Offline" && (!venueName.trim() || !address.trim())) {
      setErrorMsg("Vui lòng nhập tên địa điểm và địa chỉ sự kiện.");
      return;
    }
    if (addressType === "Online" && !onlineLink.trim()) {
      setErrorMsg("Vui lòng nhập đường link tham gia sự kiện trực tuyến.");
      return;
    }
    if (!isEdit && !personalOrganizationName && !organizerName.trim()) {
      setErrorMsg("Vui lòng nhập tên Ban tổ chức.");
      return;
    }
    if (!description.trim()) {
      setErrorMsg("Vui lòng nhập mô tả chi tiết sự kiện.");
      return;
    }

    // Validate ticket tiers (bỏ qua khi hạng vé bị khóa vì sự kiện từng xuất bản)
    for (const [idx, tier] of (ticketTypesLocked ? [] : ticketTypes).entries()) {
      if (!tier.name.trim()) {
        setErrorMsg(`Hạng vé thứ #${idx + 1} chưa có tên.`);
        return;
      }
      if (tier.price < 0) {
        setErrorMsg(`Giá vé của hạng "${tier.name}" không hợp lệ.`);
        return;
      }
      if (tier.totalQuantity <= 0) {
        setErrorMsg(`Số lượng vé của hạng "${tier.name}" phải lớn hơn 0.`);
        return;
      }
    }

    const venueValue = addressType === "Offline" ? venueName.trim() : "Trực tuyến (Online)";
    const addressValue = addressType === "Offline" ? address.trim() : onlineLink.trim();
    const cityValue = addressType === "Offline" ? city.trim() : "Online";

    // FR17, BR02: sửa thông tin quan trọng của sự kiện đang bán thì về Chờ duyệt
    // và ngừng bán tới khi Admin duyệt lại. Hỏi xác nhận trước khi lưu (UC14 ngoại lệ 5).
    if (isEdit && editingEvent && isPublicEdit) {
      const keyFieldsChanged =
        title.trim() !== editingEvent.title ||
        categoryId !== editingEvent.categoryId ||
        new Date(startsAt).getTime() !== new Date(editingEvent.startsAt).getTime() ||
        new Date(endsAt).getTime() !== new Date(editingEvent.endsAt).getTime() ||
        venueValue !== editingEvent.venueName ||
        addressValue !== editingEvent.address ||
        cityValue !== editingEvent.city;
      if (
        keyFieldsChanged &&
        !window.confirm(
          "Bạn đang sửa thông tin quan trọng (tên, thể loại, thời gian hoặc địa điểm). " +
            "Sự kiện sẽ chuyển về Chờ duyệt và ngừng bán vé cho tới khi Admin duyệt lại; " +
            "vé đã bán vẫn có hiệu lực. Tiếp tục lưu?",
        )
      ) {
        return;
      }
    }

    setSubmitting(true);

    try {
      let coverImageFileId: string | undefined;
      let payloadDetailImages: EventImageRequest[] | undefined;

      if (coverImage || detailImages.length > 0) {
        setSubmitStage("Đang tải ảnh lên MinIO...");
      }

      if (coverImage) {
        const uploadedCover = await uploadEventImage(coverImage.file, "covers");
        coverImageFileId = uploadedCover.id;
      }

      if (detailImages.length > 0) {
        const uploadedDetails = await uploadEventImagesBatch(
          detailImages.map((item) => item.file),
          "details"
        );
        payloadDetailImages = uploadedDetails.map((uploaded, index) => ({
          fileId: uploaded.id,
          caption: detailImages[index]?.caption.trim() || undefined,
        }));
      }

      setSubmitStage("Đang gửi sự kiện lên hệ thống...");

      const payloadTicketTypes: TicketTypeRequest[] = ticketTypes.map((tier) => ({
        name: tier.name.trim(),
        price: Number(tier.price),
        totalQuantity: Number(tier.totalQuantity),
        maxQuantityPerOrder: Number(tier.maxQuantityPerOrder) || 5,
        saleStartsAt: tier.saleStartsAt
          ? new Date(tier.saleStartsAt).toISOString()
          : new Date().toISOString(),
        saleEndsAt: tier.saleEndsAt
          ? new Date(tier.saleEndsAt).toISOString()
          : new Date(endsAt).toISOString(),
      }));

      if (isEdit && editingEvent) {
        // Ảnh cũ giữ lại + ảnh mới tải lên; ảnh bìa không đổi thì gửi lại mã cũ.
        const keptDetailImages: EventImageRequest[] = existingDetailImages.map((img) => ({
          fileId: img.fileId,
          caption: img.caption?.trim() || undefined,
        }));
        let saved = await updateEvent(editingEvent.id, {
          title: title.trim(),
          description: description.trim(),
          categoryId,
          venueName: venueValue,
          address: addressValue,
          city: cityValue,
          startsAt: new Date(startsAt).toISOString(),
          endsAt: new Date(endsAt).toISOString(),
          coverImageFileId: coverImageFileId ?? existingCover?.fileId ?? null,
          detailImages: [...keptDetailImages, ...(payloadDetailImages ?? [])],
          ticketTypes: ticketTypesLocked ? null : payloadTicketTypes,
        });
        if (submitAfterSaveRef.current && canSubmitForReview) {
          setSubmitStage("Đang gửi duyệt...");
          saved = await submitEvent(saved.id);
        }
        setSavedEvent(saved);
      } else {
        await createEvent({
          title: title.trim(),
          description: description.trim(),
          categoryId,
          venueName: venueValue,
          address: addressValue,
          city: cityValue,
          startsAt: new Date(startsAt).toISOString(),
          endsAt: new Date(endsAt).toISOString(),
          ...(personalOrganizationName
            ? {}
            : {
                organizerName: organizerName.trim(),
                organizerInfo: organizerInfo.trim() || organizerName.trim(),
              }),
          coverImageFileId,
          detailImages: payloadDetailImages,
          ticketTypes: payloadTicketTypes,
        });
      }

      setIsSuccess(true);
    } catch (err: unknown) {
      const msg =
        (err as { response?: { data?: { message?: string; error?: string } }; message?: string })
          ?.response?.data?.message ||
        (err as { message?: string })?.message ||
        "Tạo sự kiện thất bại. Vui lòng kiểm tra lại thông tin.";
      setErrorMsg(msg);
    } finally {
      setSubmitting(false);
    }
  };

  // SUCCESS SCREEN (chế độ sửa)
  if (isSuccess && isEdit) {
    const status = savedEvent?.status;
    const message =
      status === "PendingApproval"
        ? "Sự kiện đang chờ Admin duyệt. Trong thời gian chờ duyệt, sự kiện không hiển thị và không bán vé; vé đã bán vẫn có hiệu lực."
        : status === "Published" || status === "Paused"
          ? "Thay đổi đã được áp dụng, sự kiện giữ nguyên trạng thái."
          : "Đã lưu. Bạn có thể gửi duyệt khi sẵn sàng.";
    return (
      <div className="mx-auto max-w-2xl py-16 px-4 text-center space-y-6">
        <div className="w-20 h-20 rounded-full bg-emerald-500/20 text-emerald-400 flex items-center justify-center mx-auto ring-8 ring-emerald-500/10">
          <CheckCircle2 className="w-10 h-10" />
        </div>
        <div className="space-y-2">
          <h1 className="text-2xl font-bold text-white">Đã lưu thay đổi!</h1>
          <p className="text-sm text-slate-400 max-w-md mx-auto">{message}</p>
        </div>
        <button
          onClick={() => navigate("/organizer/events")}
          className="px-6 py-2.5 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-sm transition-colors shadow-lg shadow-emerald-500/20"
        >
          Xem danh sách sự kiện của tôi
        </button>
      </div>
    );
  }

  if (loadingEdit) {
    return (
      <div className="flex items-center justify-center gap-2 py-24 text-sm text-slate-400">
        <Loader2 className="w-5 h-5 animate-spin text-emerald-400" />
        Đang tải sự kiện...
      </div>
    );
  }

  // SUCCESS SCREEN
  if (isSuccess) {
    return (
      <div className="mx-auto max-w-2xl py-16 px-4 text-center space-y-6">
        <div className="w-20 h-20 rounded-full bg-emerald-500/20 text-emerald-400 flex items-center justify-center mx-auto ring-8 ring-emerald-500/10">
          <CheckCircle2 className="w-10 h-10" />
        </div>
        <div className="space-y-2">
          <h1 className="text-2xl font-bold text-white">Sự kiện đã được gửi duyệt!</h1>
          <p className="text-sm text-slate-400 max-w-md mx-auto">
            Sự kiện <span className="text-emerald-400 font-semibold">"{title}"</span> đã được
            tạo thành công và đang chuyển sang hàng đợi kiểm duyệt của Admin. Khi được duyệt, vé sẽ tự
            động mở bán trên trang chủ.
          </p>
        </div>

        <div className="flex flex-col sm:flex-row items-center justify-center gap-3 pt-4">
          <button
            onClick={() => navigate("/organizer/events")}
            className="w-full sm:w-auto px-6 py-2.5 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-sm transition-colors shadow-lg shadow-emerald-500/20"
          >
            Xem danh sách sự kiện của tôi
          </button>
          <button
            onClick={() => {
              setIsSuccess(false);
              setTitle("");
              setDescription("");
              setStartsAt("");
              setEndsAt("");
              setVenueName("");
              setAddress("");
              handleRemoveCoverImage();
              detailImages.forEach((img) => URL.revokeObjectURL(img.previewUrl));
              setDetailImages([]);
            }}
            className="w-full sm:w-auto px-6 py-2.5 rounded-xl bg-slate-900 border border-slate-700 hover:bg-slate-800 text-white font-semibold text-sm transition-colors"
          >
            Tạo thêm sự kiện khác
          </button>
        </div>
      </div>
    );
  }

  return (
    <div className="max-w-4xl mx-auto px-4 py-8 space-y-8">
      {/* Header */}
      <div className="flex items-center justify-between border-b border-slate-800/80 pb-5">
        <div>
          <button
            type="button"
            onClick={() => navigate(-1)}
            className="inline-flex items-center gap-1.5 text-xs text-slate-400 hover:text-white transition-colors mb-2"
          >
            <ArrowLeft className="w-3.5 h-3.5" />
            <span>Quay lại</span>
          </button>
          <h1 className="text-2xl font-bold text-white flex items-center gap-2">
            <Sparkles className="w-6 h-6 text-emerald-400" />
            {isEdit ? "Chỉnh sửa sự kiện" : "Tạo sự kiện & Mở bán vé"}
          </h1>
          <p className="text-xs text-slate-400 mt-1">
            {isEdit
              ? "Cập nhật thông tin sự kiện, thời gian, địa điểm và hình ảnh"
              : "Thiết lập thông tin sự kiện, thời gian, địa điểm và cấu hình các hạng vé mở bán"}
          </p>
        </div>
      </div>

      {/* UC14 3D: xem lý do từ chối trước khi sửa và gửi lại */}
      {editingEvent?.status === "Rejected" && editingEvent.lastReviewNote && (
        <div className="p-4 rounded-xl bg-orange-500/10 border border-orange-500/30 text-orange-300 text-xs">
          <span className="font-semibold">Lý do Admin từ chối: </span>
          {editingEvent.lastReviewNote}
        </div>
      )}

      {/* FR17, BR02 */}
      {isPublicEdit && (
        <div className="p-4 rounded-xl bg-amber-500/10 border border-amber-500/30 text-amber-300 text-xs">
          Sự kiện đang {editingEvent?.status === "Paused" ? "tạm dừng bán" : "mở bán"}. Sửa mô tả
          hoặc hình ảnh được áp dụng ngay. Sửa tên, thể loại, thời gian hoặc địa điểm sẽ đưa sự kiện
          về Chờ duyệt và ngừng bán vé cho tới khi Admin duyệt lại; vé đã bán vẫn có hiệu lực.
        </div>
      )}

      {/* Error alert */}
      {errorMsg && (
        <div className="p-4 rounded-xl bg-red-500/10 border border-red-500/30 text-red-400 text-xs flex items-center gap-3">
          <AlertCircle className="w-5 h-5 shrink-0" />
          <span>{errorMsg}</span>
        </div>
      )}

      {/* Main Form */}
      <form onSubmit={handleSubmit} className="space-y-8">
        {/* 1. THÔNG TIN CHÍNH */}
        <div className="bg-[#12181A] border border-[#2d2d2d] rounded-2xl p-6 space-y-5">
          <div className="flex items-center gap-2 text-sm font-bold text-emerald-400 uppercase tracking-wider">
            <FileText className="w-4 h-4" />
            <span>1. Thông tin tổng quan sự kiện</span>
          </div>

          <div className="space-y-4">
            <div>
              <label className="block text-xs font-medium text-slate-300 mb-1.5">
                Tên sự kiện <span className="text-emerald-400">*</span>
              </label>
              <input
                type="text"
                placeholder="VD: Neon Pulse — Đại nhạc hội Live in Saigon 2026"
                value={title}
                onChange={(e) => setTitle(e.target.value)}
                maxLength={200}
                required
                className="w-full bg-slate-900/90 border border-slate-700 rounded-xl px-4 py-2.5 text-sm text-white placeholder-slate-500 focus:outline-none focus:border-emerald-500"
              />
              <div className="text-right text-[11px] text-slate-500 mt-1">
                {title.length}/200 ký tự
              </div>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
              <div>
                <label className="block text-xs font-medium text-slate-300 mb-1.5">
                  Thể loại sự kiện <span className="text-emerald-400">*</span>
                </label>
                {loadingCategories ? (
                  <div className="flex items-center gap-2 text-xs text-slate-400 py-2.5">
                    <Loader2 className="w-4 h-4 animate-spin text-emerald-400" />
                    Đang tải danh mục...
                  </div>
                ) : (
                  <select
                    value={categoryId}
                    onChange={(e) => setCategoryId(e.target.value)}
                    className="w-full bg-slate-900/90 border border-slate-700 rounded-xl px-3 py-2.5 text-sm text-white focus:outline-none focus:border-emerald-500"
                  >
                    {categories.map((c) => (
                      <option key={c.id} value={c.id}>
                        {c.name}
                      </option>
                    ))}
                  </select>
                )}
              </div>

              {!isEdit && personalOrganizationName && (
              <div>
                <label className="block text-xs font-medium text-slate-300 mb-1.5">
                  Ban tổ chức
                </label>
                <div className="relative">
                  <Building2 className="w-4 h-4 text-slate-500 absolute left-3.5 top-3" />
                  <input
                    type="text"
                    value={personalOrganizationName}
                    readOnly
                    className="w-full bg-slate-900/50 border border-slate-800 rounded-xl pl-10 pr-4 py-2.5 text-sm text-slate-300 cursor-default focus:outline-none"
                  />
                </div>
                <p className="text-[11px] text-slate-500 mt-1">
                  Theo thông tin tổ chức Admin đã duyệt.
                </p>
              </div>
              )}

              {!isEdit && !personalOrganizationName && (
              <div>
                <label className="block text-xs font-medium text-slate-300 mb-1.5">
                  Tên Ban tổ chức <span className="text-emerald-400">*</span>
                </label>
                <div className="relative">
                  <Building2 className="w-4 h-4 text-slate-500 absolute left-3.5 top-3" />
                  <input
                    type="text"
                    placeholder="VD: Cty Cổ phần Giải trí EventGO"
                    value={organizerName}
                    onChange={(e) => setOrganizerName(e.target.value)}
                    required
                    className="w-full bg-slate-900/90 border border-slate-700 rounded-xl pl-10 pr-4 py-2.5 text-sm text-white placeholder-slate-500 focus:outline-none focus:border-emerald-500"
                  />
                </div>
              </div>
              )}
            </div>

            {!isEdit && !personalOrganizationName && (
            <div>
              <label className="block text-xs font-medium text-slate-300 mb-1.5">
                Giới thiệu Ban tổ chức (Tùy chọn)
              </label>
              <textarea
                rows={2}
                placeholder="Thông tin ngắn về đơn vị tổ chức, kinh nghiệm tổ chức các sự kiện..."
                value={organizerInfo}
                onChange={(e) => setOrganizerInfo(e.target.value)}
                className="w-full bg-slate-900/90 border border-slate-700 rounded-xl p-3 text-sm text-white placeholder-slate-500 focus:outline-none focus:border-emerald-500"
              />
            </div>
            )}

            {/* Ảnh bìa sự kiện (Chỉ 1 ảnh) */}
            <div>
              <div className="flex items-center justify-between mb-1.5">
                <label className="block text-xs font-medium text-slate-300">
                  Ảnh bìa sự kiện (Chỉ đăng tối đa 1 ảnh)
                </label>
                <span className="text-[11px] text-slate-500">
                  JPG, PNG, WEBP, GIF · Tối đa 10MB
                </span>
              </div>

              <input
                ref={coverInputRef}
                type="file"
                accept="image/jpeg,image/png,image/webp,image/gif"
                onChange={(e) => handleSelectCoverFiles(e.target.files)}
                className="hidden"
              />

              {coverImage ? (
                <div className="relative rounded-xl overflow-hidden border border-slate-700 bg-slate-900/80">
                  <div className="aspect-[16/7] w-full bg-slate-950 flex items-center justify-center overflow-hidden">
                    <img
                      src={coverImage.previewUrl}
                      alt="Ảnh bìa sự kiện"
                      className="w-full h-full object-cover"
                    />
                  </div>
                  <div className="flex flex-wrap items-center justify-between gap-2 px-4 py-2.5 bg-slate-900/95 border-t border-slate-800">
                    <div className="min-w-0">
                      <p className="text-xs font-medium text-white truncate">
                        {coverImage.file.name}
                      </p>
                      <p className="text-[11px] text-slate-400">
                        {formatFileSize(coverImage.file.size)} · Sẵn sàng lưu lên MinIO
                      </p>
                    </div>
                    <div className="flex items-center gap-2">
                      <button
                        type="button"
                        onClick={() => coverInputRef.current?.click()}
                        className="px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-xs font-medium text-slate-200 transition-colors"
                      >
                        Đổi ảnh khác
                      </button>
                      <button
                        type="button"
                        onClick={handleRemoveCoverImage}
                        className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-red-500/10 hover:bg-red-500/20 text-xs font-medium text-red-400 border border-red-500/20 transition-colors"
                      >
                        <Trash2 className="w-3.5 h-3.5" />
                        <span>Xóa</span>
                      </button>
                    </div>
                  </div>
                </div>
              ) : existingCover ? (
                <div className="relative rounded-xl overflow-hidden border border-slate-700 bg-slate-900/80">
                  <div className="aspect-[16/7] w-full bg-slate-950 flex items-center justify-center overflow-hidden">
                    <img
                      src={existingCover.url}
                      alt="Ảnh bìa hiện tại"
                      className="w-full h-full object-cover"
                    />
                  </div>
                  <div className="flex flex-wrap items-center justify-between gap-2 px-4 py-2.5 bg-slate-900/95 border-t border-slate-800">
                    <p className="text-xs font-medium text-white">Ảnh bìa hiện tại</p>
                    <div className="flex items-center gap-2">
                      <button
                        type="button"
                        onClick={() => coverInputRef.current?.click()}
                        className="px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-xs font-medium text-slate-200 transition-colors"
                      >
                        Đổi ảnh khác
                      </button>
                      <button
                        type="button"
                        onClick={() => setExistingCover(null)}
                        className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-red-500/10 hover:bg-red-500/20 text-xs font-medium text-red-400 border border-red-500/20 transition-colors"
                      >
                        <Trash2 className="w-3.5 h-3.5" />
                        <span>Xóa</span>
                      </button>
                    </div>
                  </div>
                </div>
              ) : (
                <div
                  role="button"
                  tabIndex={0}
                  onClick={() => coverInputRef.current?.click()}
                  onKeyDown={(e) => {
                    if (e.key === "Enter" || e.key === " ") {
                      e.preventDefault();
                      coverInputRef.current?.click();
                    }
                  }}
                  onDragOver={(e) => {
                    e.preventDefault();
                    setCoverDragOver(true);
                  }}
                  onDragLeave={() => setCoverDragOver(false)}
                  onDrop={(e) => {
                    e.preventDefault();
                    setCoverDragOver(false);
                    handleSelectCoverFiles(e.dataTransfer.files);
                  }}
                  className={`flex flex-col items-center justify-center gap-2 rounded-xl border-2 border-dashed px-4 py-8 cursor-pointer transition-colors ${
                    coverDragOver
                      ? "border-emerald-400 bg-emerald-500/10"
                      : "border-slate-700 bg-slate-900/60 hover:border-emerald-500/60 hover:bg-slate-900/90"
                  }`}
                >
                  <div className="w-11 h-11 rounded-full bg-emerald-500/10 text-emerald-400 flex items-center justify-center">
                    <ImagePlus className="w-5 h-5" />
                  </div>
                  <div className="text-center">
                    <p className="text-xs font-semibold text-slate-200">
                      Nhấn để chọn hoặc kéo thả ảnh bìa vào đây
                    </p>
                    <p className="text-[11px] text-slate-500 mt-0.5">
                      Khuyên dùng tỉ lệ ngang 16:9 (VD: 1280×720) · Chỉ chọn 1 ảnh
                    </p>
                  </div>
                </div>
              )}
            </div>
          </div>
        </div>

        {/* 2. THỜI GIAN VÀ ĐỊA ĐIỂM */}
        <div className="bg-[#12181A] border border-[#2d2d2d] rounded-2xl p-6 space-y-5">
          <div className="flex items-center gap-2 text-sm font-bold text-emerald-400 uppercase tracking-wider">
            <Clock className="w-4 h-4" />
            <span>2. Thời gian & Địa điểm tổ chức</span>
          </div>

          {/* Time Picker */}
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
            <div>
              <label className="block text-xs font-medium text-slate-300 mb-1.5">
                Thời gian bắt đầu sự kiện <span className="text-emerald-400">*</span>
              </label>
              <div className="relative">
                <input
                  type="datetime-local"
                  value={startsAt}
                  onChange={(e) => setStartsAt(e.target.value)}
                  required
                  className="w-full bg-slate-900/90 border border-slate-700 rounded-xl px-3 py-2.5 text-sm text-white focus:outline-none focus:border-emerald-500"
                />
              </div>
            </div>

            <div>
              <label className="block text-xs font-medium text-slate-300 mb-1.5">
                Thời gian kết thúc sự kiện <span className="text-emerald-400">*</span>
              </label>
              <div className="relative">
                <input
                  type="datetime-local"
                  value={endsAt}
                  onChange={(e) => setEndsAt(e.target.value)}
                  required
                  className="w-full bg-slate-900/90 border border-slate-700 rounded-xl px-3 py-2.5 text-sm text-white focus:outline-none focus:border-emerald-500"
                />
              </div>
            </div>
          </div>

          {/* Address Type Switch */}
          <div className="pt-2">
            <label className="block text-xs font-medium text-slate-300 mb-2">
              Hình thức tổ chức
            </label>
            <div className="grid grid-cols-2 gap-3 max-w-sm">
              <button
                type="button"
                onClick={() => setAddressType("Offline")}
                className={`py-2 px-4 rounded-xl border text-xs font-semibold flex items-center justify-center gap-2 transition-all ${addressType === "Offline"
                    ? "bg-emerald-500/15 border-emerald-500 text-emerald-400"
                    : "bg-slate-900 border-slate-700 text-slate-400 hover:border-slate-600"
                  }`}
              >
                <MapPin className="w-4 h-4" />
                Trực tiếp (Offline)
              </button>
              <button
                type="button"
                onClick={() => setAddressType("Online")}
                className={`py-2 px-4 rounded-xl border text-xs font-semibold flex items-center justify-center gap-2 transition-all ${addressType === "Online"
                    ? "bg-emerald-500/15 border-emerald-500 text-emerald-400"
                    : "bg-slate-900 border-slate-700 text-slate-400 hover:border-slate-600"
                  }`}
              >
                <Globe className="w-4 h-4" />
                Trực tuyến (Online)
              </button>
            </div>
          </div>

          {/* Offline details */}
          {addressType === "Offline" ? (
            <div className="space-y-4 pt-2">
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                <div>
                  <label className="block text-xs font-medium text-slate-300 mb-1.5">
                    Tên địa điểm / Tòa nhà <span className="text-emerald-400">*</span>
                  </label>
                  <input
                    type="text"
                    placeholder="VD: Nhà thi đấu Phú Thọ, Trung tâm Hội nghị SECC..."
                    value={venueName}
                    onChange={(e) => setVenueName(e.target.value)}
                    required={addressType === "Offline"}
                    className="w-full bg-slate-900/90 border border-slate-700 rounded-xl px-4 py-2.5 text-sm text-white placeholder-slate-500 focus:outline-none focus:border-emerald-500"
                  />
                </div>
                <div>
                  <label className="block text-xs font-medium text-slate-300 mb-1.5">
                    Tỉnh / Thành phố <span className="text-emerald-400">*</span>
                  </label>
                  <input
                    type="text"
                    placeholder="VD: TP. Hồ Chí Minh, Hà Nội, Đà Nẵng..."
                    value={city}
                    onChange={(e) => setCity(e.target.value)}
                    required={addressType === "Offline"}
                    className="w-full bg-slate-900/90 border border-slate-700 rounded-xl px-4 py-2.5 text-sm text-white placeholder-slate-500 focus:outline-none focus:border-emerald-500"
                  />
                </div>
              </div>

              <div>
                <label className="block text-xs font-medium text-slate-300 mb-1.5">
                  Địa chỉ chi tiết <span className="text-emerald-400">*</span>
                </label>
                <input
                  type="text"
                  placeholder="VD: Số 1 Lữ Gia, Phường 15, Quận 11"
                  value={address}
                  onChange={(e) => setAddress(e.target.value)}
                  required={addressType === "Offline"}
                  className="w-full bg-slate-900/90 border border-slate-700 rounded-xl px-4 py-2.5 text-sm text-white placeholder-slate-500 focus:outline-none focus:border-emerald-500"
                />
              </div>
            </div>
          ) : (
            <div className="pt-2">
              <label className="block text-xs font-medium text-slate-300 mb-1.5">
                Link tham gia hoặc Nền tảng phát sóng <span className="text-emerald-400">*</span>
              </label>
              <input
                type="text"
                placeholder="VD: https://meet.google.com/abc-xyz hoặc Zoom Link"
                value={onlineLink}
                onChange={(e) => setOnlineLink(e.target.value)}
                required={addressType === "Online"}
                className="w-full bg-slate-900/90 border border-slate-700 rounded-xl px-4 py-2.5 text-sm text-white placeholder-slate-500 focus:outline-none focus:border-emerald-500"
              />
            </div>
          )}
        </div>

        {/* 3. MÔ TẢ CHI TIẾT */}
        <div className="bg-[#12181A] border border-[#2d2d2d] rounded-2xl p-6 space-y-4">
          <div className="flex items-center gap-2 text-sm font-bold text-emerald-400 uppercase tracking-wider">
            <Calendar className="w-4 h-4" />
            <span>3. Nội dung & Giới thiệu sự kiện</span>
          </div>

          <div>
            <label className="block text-xs font-medium text-slate-300 mb-1.5">
              Mô tả chi tiết sự kiện <span className="text-emerald-400">*</span>
            </label>
            <textarea
              rows={6}
              placeholder="Giới thiệu chương trình biểu diễn, danh sách nghệ sĩ/diễn giả tham dự, lịch trình chi tiết và các quy định tham gia sự kiện..."
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              required
              className="w-full bg-slate-900/90 border border-slate-700 rounded-xl p-4 text-sm text-white placeholder-slate-500 focus:outline-none focus:border-emerald-500 leading-relaxed"
            />
          </div>

          {/* Ảnh chi tiết sự kiện & bố trí chỗ ngồi (Nhiều ảnh) */}
          <div className="pt-2 space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div>
                <label className="block text-xs font-medium text-slate-300">
                  Hình ảnh chi tiết sự kiện, bố trí chỗ ngồi (Đăng nhiều ảnh)
                </label>
                <p className="text-[11px] text-slate-500 mt-0.5">
                  Tải lên ảnh sân khấu, sơ đồ chỗ ngồi, lịch trình hoặc không gian sự kiện · Tối đa {MAX_DETAIL_IMAGES} ảnh
                </p>
              </div>
              <span className="text-xs font-semibold text-emerald-400 bg-emerald-500/10 border border-emerald-500/20 px-2.5 py-1 rounded-full">
                {existingDetailImages.length + detailImages.length}/{MAX_DETAIL_IMAGES} ảnh
              </span>
            </div>

            {existingDetailImages.length > 0 && (
              <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
                {existingDetailImages.map((img) => (
                  <div
                    key={img.id}
                    className="relative rounded-xl overflow-hidden border border-slate-800 bg-slate-950 aspect-video"
                  >
                    <img
                      src={img.url}
                      alt={img.caption || "Ảnh chi tiết hiện tại"}
                      className="w-full h-full object-cover"
                    />
                    <button
                      type="button"
                      onClick={() =>
                        setExistingDetailImages((prev) => prev.filter((x) => x.id !== img.id))
                      }
                      className="absolute top-2 right-2 p-1.5 rounded-lg bg-black/70 hover:bg-red-500 text-white transition-colors"
                      title="Bỏ ảnh này"
                    >
                      <X className="w-3.5 h-3.5" />
                    </button>
                  </div>
                ))}
              </div>
            )}

            <input
              ref={detailInputRef}
              type="file"
              multiple
              accept="image/jpeg,image/png,image/webp,image/gif"
              onChange={(e) => handleAddDetailFiles(e.target.files)}
              className="hidden"
            />

            <div
              role="button"
              tabIndex={0}
              onClick={() => detailInputRef.current?.click()}
              onKeyDown={(e) => {
                if (e.key === "Enter" || e.key === " ") {
                  e.preventDefault();
                  detailInputRef.current?.click();
                }
              }}
              onDragOver={(e) => {
                e.preventDefault();
                setDetailDragOver(true);
              }}
              onDragLeave={() => setDetailDragOver(false)}
              onDrop={(e) => {
                e.preventDefault();
                setDetailDragOver(false);
                handleAddDetailFiles(e.dataTransfer.files);
              }}
              className={`flex flex-col items-center justify-center gap-2 rounded-xl border-2 border-dashed px-4 py-6 cursor-pointer transition-colors ${
                detailDragOver
                  ? "border-emerald-400 bg-emerald-500/10"
                  : "border-slate-700 bg-slate-900/60 hover:border-emerald-500/60 hover:bg-slate-900/90"
              }`}
            >
              <div className="w-10 h-10 rounded-full bg-emerald-500/10 text-emerald-400 flex items-center justify-center">
                <Images className="w-5 h-5" />
              </div>
              <div className="text-center">
                <p className="text-xs font-semibold text-slate-200">
                  Nhấn để chọn nhiều ảnh hoặc kéo thả vào đây
                </p>
                <p className="text-[11px] text-slate-500 mt-0.5">
                  Hỗ trợ JPG, PNG, WEBP, GIF · Tối đa 10MB / ảnh · Lưu trữ trên MinIO
                </p>
              </div>
            </div>

            {detailImages.length > 0 && (
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-4 pt-1">
                {detailImages.map((item, idx) => (
                  <div
                    key={item.id}
                    className="rounded-xl border border-slate-800 bg-slate-900/80 overflow-hidden flex flex-col"
                  >
                    <div className="relative aspect-video bg-slate-950 overflow-hidden">
                      <img
                        src={item.previewUrl}
                        alt={item.caption || item.file.name}
                        className="w-full h-full object-cover"
                      />
                      <span className="absolute top-2 left-2 px-2 py-0.5 rounded-md bg-black/70 text-[11px] font-bold text-emerald-400">
                        #{idx + 1}
                      </span>
                      <div className="absolute top-2 right-2 flex items-center gap-1">
                        {idx > 0 && (
                          <button
                            type="button"
                            onClick={() => handleMoveDetailImage(idx, -1)}
                            className="p-1.5 rounded-lg bg-black/70 hover:bg-slate-800 text-white transition-colors"
                            title="Di chuyển lên trước"
                          >
                            <ChevronLeft className="w-3.5 h-3.5" />
                          </button>
                        )}
                        {idx < detailImages.length - 1 && (
                          <button
                            type="button"
                            onClick={() => handleMoveDetailImage(idx, 1)}
                            className="p-1.5 rounded-lg bg-black/70 hover:bg-slate-800 text-white transition-colors"
                            title="Di chuyển ra sau"
                          >
                            <ChevronRight className="w-3.5 h-3.5" />
                          </button>
                        )}
                        <button
                          type="button"
                          onClick={() => handleRemoveDetailImage(item.id)}
                          className="p-1.5 rounded-lg bg-black/70 hover:bg-red-500 text-white transition-colors"
                          title="Xóa ảnh này"
                        >
                          <X className="w-3.5 h-3.5" />
                        </button>
                      </div>
                    </div>
                    <div className="p-3 space-y-2">
                      <div className="flex items-center justify-between gap-2 text-[11px] text-slate-400">
                        <span className="truncate">{item.file.name}</span>
                        <span className="shrink-0">{formatFileSize(item.file.size)}</span>
                      </div>
                      <input
                        type="text"
                        placeholder="Chú thích ảnh (VD: Sơ đồ chỗ ngồi, Khu vực VIP...)"
                        value={item.caption}
                        maxLength={500}
                        onChange={(e) =>
                          handleUpdateDetailCaption(item.id, e.target.value)
                        }
                        className="w-full bg-slate-950/80 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white placeholder-slate-500 focus:outline-none focus:border-emerald-500"
                      />
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>

        {/* 4. CẤU HÌNH CÁC HẠNG VÉ */}
        <div className="bg-[#12181A] border border-[#2d2d2d] rounded-2xl p-6 space-y-5">
          <div className="flex items-center justify-between border-b border-slate-800 pb-4">
            <div className="flex items-center gap-2 text-sm font-bold text-emerald-400 uppercase tracking-wider">
              <Ticket className="w-4 h-4" />
              <span>4. Danh sách hạng vé mở bán</span>
            </div>
            {!ticketTypesLocked && (
            <button
              type="button"
              onClick={handleAddTicketTier}
              className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-emerald-500/10 border border-emerald-500/30 text-emerald-400 hover:bg-emerald-500/20 text-xs font-bold transition-all"
            >
              <Plus className="w-3.5 h-3.5" />
              <span>Thêm hạng vé</span>
            </button>
            )}
          </div>

          {ticketTypesLocked ? (
            <div className="space-y-3">
              <p className="text-xs text-slate-400">
                Sự kiện đã từng xuất bản nên có thể đã bán vé: hạng vé được giữ nguyên khi lưu.
                Giá, số lượng và tạm ngưng bán từng hạng vé chỉnh trong mục quản lý hạng vé (UC15),
                nơi hệ thống kiểm tra số vé đã bán và đang giữ.
              </p>
              <ul className="divide-y divide-slate-800 rounded-xl border border-slate-800 bg-slate-900/60">
                {(editingEvent?.ticketTypes ?? []).map((t) => (
                  <li key={t.id} className="flex items-center justify-between px-4 py-2.5 text-xs">
                    <span className="font-medium text-slate-200">{t.name}</span>
                    <span className="text-slate-400">
                      {t.price.toLocaleString("vi-VN")} {t.currency} · {t.totalQuantity} vé
                    </span>
                  </li>
                ))}
              </ul>
            </div>
          ) : (
          <div className="space-y-4">
            {ticketTypes.map((tier, index) => (
              <div
                key={index}
                className="p-4 rounded-xl bg-slate-900/60 border border-slate-800 space-y-3 relative group"
              >
                <div className="flex items-center justify-between">
                  <span className="text-xs font-bold text-slate-300">
                    Hạng vé #{index + 1}
                  </span>
                  {ticketTypes.length > 1 && (
                    <button
                      type="button"
                      onClick={() => handleRemoveTicketTier(index)}
                      className="p-1 rounded-md text-red-400/70 hover:text-red-400 hover:bg-red-500/10 transition-colors"
                      title="Xóa hạng vé này"
                    >
                      <Trash2 className="w-4 h-4" />
                    </button>
                  )}
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                  <div>
                    <label className="block text-[11px] text-slate-400 mb-1">
                      Tên hạng vé <span className="text-emerald-400">*</span>
                    </label>
                    <input
                      type="text"
                      placeholder="VD: Hạng VIP, Phổ thông GA..."
                      value={tier.name}
                      onChange={(e) => handleUpdateTicketTier(index, "name", e.target.value)}
                      required
                      className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-xs text-white focus:outline-none focus:border-emerald-500"
                    />
                  </div>

                  <div>
                    <div className="flex items-center justify-between mb-1">
                      <label className="block text-[11px] text-slate-400">
                        Giá vé (VNĐ) <span className="text-emerald-400">*</span>
                      </label>
                      <button
                        type="button"
                        onClick={() => handleUpdateTicketTier(index, "price", 0)}
                        className="text-[10px] text-emerald-400 hover:underline"
                      >
                        Miễn phí (0đ)
                      </button>
                    </div>
                    <input
                      type="number"
                      min={0}
                      step={1000}
                      placeholder="0"
                      value={tier.price}
                      onChange={(e) =>
                        handleUpdateTicketTier(index, "price", Math.max(0, Number(e.target.value)))
                      }
                      required
                      className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-xs text-white focus:outline-none focus:border-emerald-500"
                    />
                  </div>

                  <div>
                    <label className="block text-[11px] text-slate-400 mb-1">
                      Số lượng vé phát hành <span className="text-emerald-400">*</span>
                    </label>
                    <input
                      type="number"
                      min={1}
                      placeholder="100"
                      value={tier.totalQuantity}
                      onChange={(e) =>
                        handleUpdateTicketTier(
                          index,
                          "totalQuantity",
                          Math.max(1, Number(e.target.value))
                        )
                      }
                      required
                      className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-xs text-white focus:outline-none focus:border-emerald-500"
                    />
                  </div>
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-3 gap-3 pt-1 border-t border-slate-800/60">
                  <div>
                    <label className="block text-[11px] text-slate-400 mb-1">
                      Tối đa vé / Đơn hàng
                    </label>
                    <input
                      type="number"
                      min={1}
                      max={20}
                      value={tier.maxQuantityPerOrder}
                      onChange={(e) =>
                        handleUpdateTicketTier(
                          index,
                          "maxQuantityPerOrder",
                          Math.max(1, Number(e.target.value))
                        )
                      }
                      className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-xs text-white focus:outline-none focus:border-emerald-500"
                    />
                  </div>

                  <div>
                    <label className="block text-[11px] text-slate-400 mb-1">
                      Thời gian mở bán vé
                    </label>
                    <input
                      type="datetime-local"
                      value={tier.saleStartsAt}
                      onChange={(e) =>
                        handleUpdateTicketTier(index, "saleStartsAt", e.target.value)
                      }
                      className="w-full bg-slate-900 border border-slate-700 rounded-lg px-2.5 py-1.5 text-xs text-white focus:outline-none focus:border-emerald-500"
                    />
                  </div>

                  <div>
                    <label className="block text-[11px] text-slate-400 mb-1">
                      Thời gian đóng bán vé
                    </label>
                    <input
                      type="datetime-local"
                      value={tier.saleEndsAt}
                      onChange={(e) => handleUpdateTicketTier(index, "saleEndsAt", e.target.value)}
                      className="w-full bg-slate-900 border border-slate-700 rounded-lg px-2.5 py-1.5 text-xs text-white focus:outline-none focus:border-emerald-500"
                    />
                  </div>
                </div>
              </div>
            ))}
          </div>
          )}
        </div>

        {/* SUBMIT BUTTON */}
        <div className="flex items-center justify-end gap-4 pt-4 border-t border-slate-800">
          <button
            type="button"
            onClick={() => navigate("/organizer/events")}
            disabled={submitting}
            className="px-5 py-2.5 rounded-xl border border-slate-700 hover:bg-slate-800 text-slate-300 text-xs font-semibold transition-colors disabled:opacity-50"
          >
            Hủy bỏ
          </button>

          {isEdit && canSubmitForReview && (
            <button
              type="submit"
              onClick={() => {
                submitAfterSaveRef.current = false;
              }}
              disabled={submitting || !canEdit}
              className="px-5 py-2.5 rounded-xl border border-emerald-500/40 hover:bg-emerald-500/10 text-emerald-400 text-xs font-semibold transition-colors disabled:opacity-50"
            >
              Lưu, chưa gửi duyệt
            </button>
          )}

          <button
            type="submit"
            onClick={() => {
              submitAfterSaveRef.current = true;
            }}
            disabled={submitting || !canEdit}
            className="inline-flex items-center gap-2 px-6 py-2.5 rounded-xl bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-bold text-xs transition-all shadow-lg shadow-emerald-500/20 disabled:opacity-50 disabled:cursor-not-allowed"
          >
            {submitting ? (
              <>
                <Loader2 className="w-4 h-4 animate-spin" />
                <span>{submitStage}</span>
              </>
            ) : (
              <>
                <Sparkles className="w-4 h-4" />
                <span>
                  {!isEdit
                    ? "Tạo sự kiện & Gửi duyệt"
                    : canSubmitForReview
                      ? "Lưu & Gửi duyệt"
                      : "Lưu thay đổi"}
                </span>
              </>
            )}
          </button>
        </div>
      </form>
    </div>
  );
};
