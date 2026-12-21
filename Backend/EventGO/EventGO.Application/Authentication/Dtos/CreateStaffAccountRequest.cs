using System.ComponentModel.DataAnnotations;

namespace EventGO.Application.Authentication.Dtos;

/// <summary>
/// UC22 luồng 4D, FR65: Admin tạo tài khoản Nhân viên check-in hoặc Admin.
/// Mật khẩu tạm do hệ thống sinh, người dùng phải đổi ở lần đăng nhập đầu.
/// </summary>
public sealed class CreateStaffAccountRequest
{
    [Required(ErrorMessage = "Vui lòng nhập họ tên.")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "Họ tên có từ 2 đến 150 ký tự.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập email.")]
    [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    // NFR04: cùng quy tắc số điện thoại với yêu cầu Ban tổ chức.
    [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
    [StringLength(30)]
    [RegularExpression(@"^0\d{9,10}$", ErrorMessage = "Số điện thoại gồm 10–11 chữ số, bắt đầu bằng 0.")]
    public string PhoneNumber { get; set; } = string.Empty;

    /// <summary>CheckInStaff hoặc PlatformAdmin.</summary>
    [Required(ErrorMessage = "Vui lòng chọn vai trò.")]
    [StringLength(50)]
    public string Role { get; set; } = string.Empty;
}

/// <summary>Kết quả tạo tài khoản: lần duy nhất mật khẩu tạm được trả về.</summary>
public sealed class CreateStaffAccountResponse
{
    public AdminUserResponse User { get; set; } = new();

    public string TemporaryPassword { get; set; } = string.Empty;
}
