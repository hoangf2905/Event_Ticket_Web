using EventGO.Application.Authentication.Dtos;

namespace EventGO.Application.Authentication;

public enum AccountAdministrationError
{
    None,
    InvalidRole,
    SelfModificationNotAllowed,
    UserNotFound,
    Conflict,
    // Người thực hiện không còn là PlatformAdmin đang hoạt động
    // (ví dụ vừa bị Admin khác hạ quyền trong cùng thời điểm).
    ActorNotAuthorized,
    // Thao tác sẽ làm hệ thống không còn PlatformAdmin nào.
    LastPlatformAdmin,
    // Tài khoản đang là Owner của tổ chức, phải chuyển quyền trước khi khóa.
    OwnsActiveOrganizations,
    // Email đã có tài khoản (UC22 luồng 4D).
    EmailExists
}

public sealed record CreateStaffAccountResult(
    AccountAdministrationError Error,
    AdminUserResponse? User = null,
    string? TemporaryPassword = null);

public sealed record AccountAdministrationResult(
    AccountAdministrationError Error,
    AdminUserResponse? User = null);

public interface IAccountAdministrationService
{
    /// <summary>
    /// Danh sách toàn bộ tài khoản đã đăng ký (mới nhất lên đầu), hỗ trợ
    /// lọc theo từ khóa (tên/email/SĐT), vai trò, trạng thái và phân trang.
    /// </summary>
    Task<(List<AdminUserResponse> Items, int TotalCount)> ListUsersAsync(
        AdminUserListQuery query,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Tra cứu tài khoản theo email (không phân biệt hoa thường),
    /// để Admin lấy userId khi cấp vai trò hoặc khóa tài khoản.
    /// </summary>
    Task<AdminUserResponse?> FindUserByEmailAsync(
        string email,
        CancellationToken cancellationToken = default);

    Task<AccountAdministrationResult> AssignSystemRoleAsync(
        Guid actorUserId,
        Guid targetUserId,
        string role,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// UC22 luồng 4D, FR65: tạo tài khoản Nhân viên check-in hoặc Admin với mật khẩu tạm
    /// (12 ký tự ngẫu nhiên). Tài khoản phải đổi mật khẩu ở lần đăng nhập đầu.
    /// Mật khẩu tạm chỉ trả về ở đây, không ghi vào log hay nhật ký.
    /// </summary>
    Task<CreateStaffAccountResult> CreateStaffAccountAsync(
        Guid actorUserId,
        CreateStaffAccountRequest request,
        CancellationToken cancellationToken = default);

    Task<AccountAdministrationResult> UpdateAccountStatusAsync(
        Guid actorUserId,
        Guid targetUserId,
        bool isActive,
        CancellationToken cancellationToken = default);
}
