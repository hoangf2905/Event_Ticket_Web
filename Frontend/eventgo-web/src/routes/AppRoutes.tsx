import { Routes, Route, Navigate } from "react-router-dom";
import { CustomerLayout } from "../layouts/CustomerLayout/CustomerLayout";
import { OrganizerLayout } from "../layouts/OrganizerLayout/OrganizerLayout";
import { AdminLayout } from "../layouts/AdminLayout/AdminLayout";
import { StaffLayout } from "../layouts/StaffLayout/StaffLayout";
import { RoleProtectedRoute } from "./RoleProtectedRoute";

// Customer Pages
import { HomePage } from "../pages/customer/HomePage";
import { EventDetailPage } from "../pages/customer/EventDetailPage";
import { CheckoutPage } from "../pages/customer/CheckoutPage";
import { MyTicketsPage } from "../pages/customer/MyTicketsPage";
import { MyOrdersPage } from "../pages/customer/MyOrdersPage";
import { AccountPage } from "../pages/customer/AccountPage";

// Organizer Pages
import { OrganizerDashboardPage } from "../pages/organizer/DashboardPage";
import { EventListPage } from "../pages/organizer/EventListPage";
import { CreateEventPage } from "../pages/organizer/CreateEventPage";
import { EventStaffPage } from "../pages/organizer/EventStaffPage";

// Check-in Staff Pages
import { CheckInScannerPage } from "../pages/staff/CheckInScannerPage";

// Admin Pages
import { AdminDashboardPage } from "../pages/admin/DashboardPage";
import { EventApprovalPage } from "../pages/admin/EventApprovalPage";
import { OrganizerApplicationPage } from "../pages/admin/OrganizerApplicationPage";
import { CategoryManagementPage } from "../pages/admin/CategoryManagementPage";
import { UserManagementPage } from "../pages/admin/UserManagementPage";
import { TransactionPage } from "../pages/admin/TransactionPage";

// Auth Pages
import { LoginPage } from "../pages/auth/LoginPage";
import { RegisterPage } from "../pages/auth/RegisterPage";
import { ForgotPasswordPage } from "../pages/auth/ForgotPasswordPage";
import { ResetPasswordPage } from "../pages/auth/ResetPasswordPage";
import { ConfirmEmailPage } from "../pages/auth/ConfirmEmailPage";
import { SocialCallbackPage } from "../pages/auth/SocialCallbackPage";
import { UnauthorizedPage } from "../pages/auth/UnauthorizedPage";
import { ForceChangePasswordPage } from "../pages/auth/ForceChangePasswordPage";

export const AppRoutes = () => {
  return (
    <Routes>
      {/* 1. PUBLIC & CUSTOMER ROUTES */}
      <Route element={<CustomerLayout />}>
        <Route path="/" element={<HomePage />} />
        <Route path="/events/:id" element={<EventDetailPage />} />
        <Route path="/my-events" element={<Navigate to="/organizer/events" replace />} />
      </Route>

      {/* 1b. AUTHENTICATED CUSTOMER ROUTES */}
      <Route element={<RoleProtectedRoute />}>
        <Route element={<CustomerLayout />}>
          <Route path="/checkout" element={<CheckoutPage />} />
          <Route path="/my-tickets" element={<MyTicketsPage />} />
          <Route path="/my-orders" element={<MyOrdersPage />} />
          <Route path="/account" element={<AccountPage />} />
        </Route>
      </Route>

      {/* 2. AUTHENTICATION ROUTES */}
      <Route path="/login" element={<LoginPage />} />
      <Route path="/register" element={<RegisterPage />} />
      <Route path="/forgot-password" element={<ForgotPasswordPage />} />
      <Route path="/reset-password" element={<ResetPasswordPage />} />
      <Route path="/confirm-email" element={<ConfirmEmailPage />} />
      <Route path="/auth/callback/:provider" element={<SocialCallbackPage />} />
      <Route path="/unauthorized" element={<UnauthorizedPage />} />

      {/* UC01 luồng 6C: đổi mật khẩu tạm do Admin cấp, cho mọi tài khoản đã đăng nhập. */}
      <Route element={<RoleProtectedRoute />}>
        <Route path="/change-password" element={<ForceChangePasswordPage />} />
      </Route>

      {/* 3. ORGANIZER ROUTES: chỉ Ban tổ chức đã được Admin duyệt (BR13, UC14).
          Khách hàng đăng ký làm BTC ở trang tài khoản (FR10). */}
      <Route element={<RoleProtectedRoute allowedRoles={["Organizer"]} />}>
        <Route path="/organizer" element={<OrganizerLayout />}>
          <Route index element={<OrganizerDashboardPage />} />
          <Route path="events" element={<EventListPage />} />
          <Route path="create-event" element={<CreateEventPage />} />
          {/* UC20: phân công Nhân viên check-in; BTC không tự quét vé (FR42). */}
          <Route path="events/:eventId/staff" element={<EventStaffPage />} />
          <Route path="check-in" element={<Navigate to="/organizer/events" replace />} />
        </Route>
      </Route>

      {/* 3b. CHECK-IN STAFF ROUTES (UC21): tài khoản Nhân viên check-in do Admin cấp. */}
      <Route element={<RoleProtectedRoute allowedRoles={["CheckInStaff"]} />}>
        <Route element={<StaffLayout />}>
          <Route path="/staff/check-in" element={<CheckInScannerPage />} />
        </Route>
      </Route>

      {/* 4. ADMIN ROUTES (Role: Admin only) */}
      <Route element={<RoleProtectedRoute allowedRoles={["Admin"]} />}>
        <Route path="/admin" element={<AdminLayout />}>
          <Route index element={<AdminDashboardPage />} />
          <Route path="events" element={<EventApprovalPage />} />
          <Route path="organizer-applications" element={<OrganizerApplicationPage />} />
          <Route path="categories" element={<CategoryManagementPage />} />
          <Route path="users" element={<UserManagementPage />} />
          <Route path="transactions" element={<TransactionPage />} />
        </Route>
      </Route>

      {/* Catch-all fallback */}
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  );
};
