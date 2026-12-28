export type UserRole = "Admin" | "Organizer" | "Customer" | "CheckInStaff";

export interface User {
  id: string;
  email: string;
  fullName: string;
  role: UserRole;
  avatarUrl?: string;
  phoneNumber?: string;
  /** Tài khoản do Admin cấp, còn dùng mật khẩu tạm (UC01 luồng 6C). */
  mustChangePassword?: boolean;
}

// ---------- Backend API types ----------

export interface TicketTypeResponse {
  id: string;
  name: string;
  description: string;
  price: number;
  currency: string;
  totalQuantity: number;
  availableQuantity: number;
  maxQuantityPerOrder: number;
  saleStartsAt: string;
  saleEndsAt: string;
}

export interface UploadedFileResponse {
  id: string;
  originalFileName: string;
  contentType: string;
  sizeBytes: number;
  url: string;
}

export interface EventImageResponse {
  id: string;
  fileId: string;
  url: string;
  caption: string;
  displayOrder: number;
}

export interface EventImageRequest {
  fileId: string;
  caption?: string;
}

export interface EventResponse {
  id: string;
  title: string;
  slug: string;
  description: string;
  categoryId: string;
  categoryName: string;
  organizationId: string;
  organizationName: string;
  venueName: string;
  address: string;
  city: string;
  coverImageFileId?: string | null;
  coverImageUrl?: string | null;
  startsAt: string;
  endsAt: string;
  status: EventStatus;
  createdAt: string;
  publishedAt?: string;
  detailImages?: EventImageResponse[];
  ticketTypes: TicketTypeResponse[];
}

export interface SavedEventResponse extends EventResponse {
  savedAt: string;
}

export interface SavedEventStatusResponse {
  eventId: string;
  saved: boolean;
  savedAt: string;
}

export interface ManagedEventResponse extends EventResponse {
  createdByUserId: string;
  createdByName: string;
  createdByEmail: string;
  lastReviewNote?: string;
  lastReviewedAt?: string;
}

export interface EventCategoryResponse {
  id: string;
  name: string;
  slug: string;
  description: string;
  isActive: boolean;
}

export interface TicketResponse {
  id: string;
  ticketCode: string;
  eventTitle: string;
  eventStartsAt: string;
  venueName: string;
  ticketTypeName: string;
  status: string;
  issuedAt: string;
  qrToken?: string;
}

export interface TicketValidationResponse {
  ticketId: string;
  ticketCode: string;
  eventId: string;
  eventTitle: string;
  ticketTypeName: string;
  status: string;
  isCheckedIn: boolean;
  /** Thời điểm check-in (lượt này, hoặc lượt trước khi vé đã dùng — FR44). */
  checkedInAt?: string | null;
  customerName: string;
  customerEmail: string;
}

/** Sự kiện Nhân viên check-in được phân công (GET /api/check-in/my-events). */
export interface CheckInEventResponse {
  eventId: string;
  title: string;
  startsAt: string;
  endsAt: string;
  venueName: string;
  address: string;
  status: string;
  note?: string | null;
  checkInOpensAt: string;
  checkInClosesAt: string;
}

/** FR47: số vé đã check-in so với đã bán. */
export interface CheckInStatsResponse {
  eventId: string;
  checkedIn: number;
  sold: number;
}

/** UC20 bước 3: tài khoản Nhân viên check-in tìm theo email. */
export interface StaffLookupResponse {
  userId: string;
  fullName: string;
  email: string;
  alreadyAssigned: boolean;
}

/** Phân công nhân viên check-in cho sự kiện (UC20). */
export interface EventStaffAssignmentResponse {
  id: string;
  eventId: string;
  staffUserId: string;
  fullName: string;
  email: string;
  note?: string | null;
  isActive: boolean;
  assignedAt: string;
}

export interface ReservationResponse {
  id: string;
  userId: string;
  eventId: string;
  status: number | string;
  expiresAt: string;
  createdAt: string;
  items: {
    id: string;
    ticketTypeId: string;
    quantity: number;
    unitPriceSnapshot: number;
  }[];
}

export interface OrderResponse {
  id: string;
  reservationId: string;
  eventId: string;
  status: number | string;
  totalAmount: number;
  currency: string;
  expiresAt: string;
  items: {
    id: string;
    ticketTypeId: string;
    ticketTypeName: string;
    unitPriceSnapshot: number;
    quantity: number;
  }[];
}

export interface OrderPaymentSummaryResponse {
  id: string;
  provider: string;
  paymentReference: string;
  amount: number;
  currency: string;
  status: string;
  createdAt: string;
  paidAt?: string | null;
  failureReason?: string | null;
}

export interface OrderSummaryResponse {
  id: string;
  orderCode: string;
  reservationId: string;
  eventId: string;
  eventTitle: string;
  eventCoverImageUrl?: string | null;
  eventStartsAt: string;
  venueName: string;
  city: string;
  customerName: string;
  customerEmail: string;
  customerPhone: string;
  status: string;
  totalAmount: number;
  currency: string;
  createdAt: string;
  expiresAt: string;
  paidAt?: string | null;
  items: {
    id: string;
    ticketTypeId: string;
    ticketTypeName: string;
    unitPriceSnapshot: number;
    quantity: number;
  }[];
  latestPayment?: OrderPaymentSummaryResponse | null;
}

export interface CreatePaymentResponse {
  paymentId: string;
  orderId: string;
  bookingId: string;
  buildId: string;
  status: string;
  qrUrl: string;
  bankId: string;
  accountName: string;
  accountNumber: string;
  amount: number;
  currency: string;
  expiresAt: string;
}

export interface NotifyPaidResponse {
  message: string;
  orderId: string;
  bookingId: string;
  status: string;
}

export interface PaymentStatusResponse {
  orderId: string;
  bookingId: string;
  status: string;
  paidAt?: string | null;
}

export interface SaveEventRequest {
  organizationId?: string;
  organizerName?: string;
  organizerInfo?: string;
  title: string;
  description: string;
  categoryId: string;
  venueName: string;
  address: string;
  city: string;
  startsAt: string;
  endsAt: string;
  coverImageFileId?: string | null;
  detailImages?: EventImageRequest[];
  /** null khi sửa: giữ nguyên hạng vé (bắt buộc với sự kiện từng xuất bản). */
  ticketTypes: TicketTypeRequest[] | null;
}

export interface TicketTypeRequest {
  name: string;
  description?: string;
  price: number;
  totalQuantity: number;
  maxQuantityPerOrder: number;
  saleStartsAt: string;
  saleEndsAt: string;
}

// Admin & Organizer dashboard statistics (real database aggregates)
export interface AdminDashboardStatsResponse {
  totalTransactionAmount: number;
  transactionAmountThisMonth: number;
  currency: string;
  paidOrdersCount: number;
  totalUsers: number;
  newUsersThisMonth: number;
  activeUsers: number;
  pendingEventsCount: number;
  publishedEventsCount: number;
  totalActiveTickets: number;
  checkedInTickets: number;
  checkInCount: number;
  checkInAnomalyCount: number;
  paymentGateConfigured: boolean;
}

export interface OrganizerDashboardStatsResponse {
  totalEventsCount: number;
  publishedEventsCount: number;
  soldTicketsCount: number;
  checkedInTicketsCount: number;
  paidOrdersCount: number;
  totalRevenue: number;
  currency: string;
}

export interface HealthCheckResponse {
  service: string;
  status: string;
  checks?: {
    database?: string;
  };
}

// Admin order lookup (GET /api/admin/orders, FR61)
export type AdminOrderStatus =
  | "PendingPayment"
  | "Paid"
  | "Cancelled"
  | "Expired"
  | "Refunded";

export interface AdminOrderSummaryResponse {
  id: string;
  orderCode: string;
  userId: string;
  customerName: string;
  customerEmail: string;
  eventId: string;
  eventTitle: string;
  status: AdminOrderStatus | string;
  totalAmount: number;
  currency: string;
  ticketCount: number;
  latestPaymentProvider: string | null;
  latestPaymentStatus: string | null;
  createdAt: string;
  expiresAt: string;
  paidAt: string | null;
}

export interface AdminOrderEventResponse {
  id: string;
  title: string;
  startsAt: string;
  venueName: string;
  city: string;
  organizationId: string;
  organizationName: string;
}

export interface AdminOrderItemResponse {
  id: string;
  ticketTypeId: string;
  ticketTypeName: string;
  unitPriceSnapshot: number;
  quantity: number;
}

export interface AdminOrderPaymentResponse {
  id: string;
  provider: string;
  paymentReference: string;
  providerTransactionId: string | null;
  amount: number;
  currency: string;
  status: string;
  createdAt: string;
  paidAt: string | null;
  failureReason: string | null;
}

export interface AdminOrderTicketResponse {
  id: string;
  ticketCode: string;
  ticketTypeName: string;
  status: string;
  issuedAt: string;
  usedAt: string | null;
}

export interface AdminOrderStatusChangeResponse {
  fromStatus: string | null;
  toStatus: string;
  changedAt: string;
}

export interface AdminOrderDetailResponse {
  id: string;
  orderCode: string;
  userId: string;
  accountEmail: string | null;
  customerName: string;
  customerEmail: string;
  customerPhone: string;
  status: AdminOrderStatus | string;
  totalAmount: number;
  currency: string;
  createdAt: string;
  expiresAt: string;
  paidAt: string | null;
  event: AdminOrderEventResponse;
  items: AdminOrderItemResponse[];
  payments: AdminOrderPaymentResponse[];
  tickets: AdminOrderTicketResponse[];
  statusHistory: AdminOrderStatusChangeResponse[];
}

// Admin user
export interface AdminUserResponse {
  id: string;
  fullName: string;
  email: string;
  phoneNumber?: string | null;
  /** Vai hệ thống từ server (Customer, Organizer, CheckInStaff, PlatformAdmin). */
  systemRoles: string[];
  /** Vai hiển thị, suy từ systemRoles ở adminService. */
  role: UserRole;
  isActive: boolean;
  emailConfirmed?: boolean;
  mustChangePassword?: boolean;
  createdAt: string;
}

/** Vai Admin được tạo tài khoản trực tiếp (UC22 luồng 4D, FR65). */
export type StaffAccountRole = "CheckInStaff" | "PlatformAdmin";

export interface CreateStaffAccountPayload {
  fullName: string;
  email: string;
  phoneNumber: string;
  role: StaffAccountRole;
}

/** Mật khẩu tạm chỉ xuất hiện trong phản hồi này, một lần. */
export interface CreateStaffAccountResponse {
  user: AdminUserResponse;
  temporaryPassword: string;
}

/** Một dòng nhật ký thao tác quản trị (GET /api/admin/audit-logs) */
export interface AdminAuditLogItem {
  id: string;
  /** null: thao tác do hệ thống thực hiện, actorName là "Hệ thống" */
  actorUserId: string | null;
  actorEmail: string;
  actorName: string;
  /** Ví dụ: event.approve, user.assign-role, category.create */
  action: string;
  targetType: string;
  targetId: string;
  /** JSON giá trị trước thay đổi (null khi tạo mới) */
  beforeJson: string | null;
  /** JSON giá trị sau thay đổi */
  afterJson: string | null;
  reason: string | null;
  ipAddress: string | null;
  /** Mã tra cứu request (header X-Correlation-Id), dùng để tìm log máy chủ */
  correlationId: string | null;
  createdAt: string;
}

/** Trạng thái sự kiện (tên enum từ API). Approved chỉ còn ở dữ liệu cũ. */
export type EventStatus =
  | "Draft"
  | "PendingApproval"
  | "Approved"
  | "Rejected"
  | "Published"
  | "Paused"
  | "Hidden"
  | "Cancelled"
  | "Completed";

/** Kết quả Admin ẩn sự kiện: paidOrderCount > 0 thì nên hủy và hoàn tiền */
export interface HideEventResponse {
  event: ManagedEventResponse;
  paidOrderCount: number;
}

// ---------- Legacy frontend-only types (kept for backward compat) ----------
export interface EventItem {
  id: number;
  title: string;
  date: string;
  place: string;
  price: string;
  category: string;
  image?: string;
  featured?: boolean;
  status?: "Draft" | "Pending" | "Approved" | "Rejected";
  organizerName?: string;
}

export interface TicketItem {
  id: string;
  ticketCode: string;
  eventName: string;
  eventDate: string;
  venue: string;
  tierName: string;
  price: number;
  qrCodeUrl: string;
  status: "Valid" | "Used" | "Cancelled";
  holderName: string;
}

// ---------- Đăng ký Ban tổ chức (FR10, FR66) ----------

export type OrganizerApplicationStatus = "Pending" | "Approved" | "Rejected";

/** Yêu cầu làm Ban tổ chức (GET /api/organizer-applications/mine, /api/admin/organizer-applications) */
export interface OrganizerApplicationResponse {
  id: string;
  userId: string;
  applicantName: string;
  applicantEmail: string;
  organizationName: string;
  contactEmail: string;
  contactPhone: string;
  description: string;
  status: OrganizerApplicationStatus;
  /** Lý do từ chối, hoặc ghi chú khi duyệt */
  reviewNote: string | null;
  createdAt: string;
  reviewedAt: string | null;
  /** Vai hệ thống hiện tại của người nộp (Customer, Organizer, PlatformAdmin) */
  applicantSystemRoles: string[];
}

/** Một trang danh sách kèm tổng số (header X-Total-Count), NFR10 */
export interface PagedResult<T> {
  items: T[];
  totalCount: number;
}

/** Tổ chức của tôi (GET /api/organizations/mine) */
export interface MyOrganizationResponse {
  id: string;
  name: string;
  description: string;
  contactEmail: string;
  contactPhone: string;
  address: string;
  myRole: "Owner" | "Manager" | "Staff";
  /** Tổ chức cá nhân: tạo từ yêu cầu BTC đã duyệt, nhận sự kiện không chỉ định tổ chức */
  isPersonal: boolean;
  createdAt: string;
}

export interface SubmitOrganizerApplicationPayload {
  organizationName: string;
  contactEmail: string;
  contactPhone: string;
  description: string;
}

// ---------- Chatbot AI (FR53, FR54, FR55) ----------

export type ChatRole = "user" | "assistant";

export interface ChatMessageDto {
  role: ChatRole;
  content: string;
}

export interface ChatSuggestedEventDto {
  id: string;
  title: string;
  slug: string;
  startsAt: string;
  city: string;
  venueName: string;
  minPrice: number | null;
}

export interface ChatRequest {
  message: string;
  history?: ChatMessageDto[];
}

export interface ChatResponse {
  reply: string;
  suggestedEvents: ChatSuggestedEventDto[];
}
