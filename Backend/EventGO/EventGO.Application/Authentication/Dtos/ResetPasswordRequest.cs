using System.ComponentModel.DataAnnotations;

namespace EventGO.Application.Authentication.Dtos;

public sealed class ResetPasswordRequest
{
    // Token trong liên kết email tự xác định tài khoản; không cần email.
    [Required(ErrorMessage = "Vui lòng cung cấp mã đặt lại mật khẩu.")]
    [StringLength(128)]
    public string Token { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu mới.")]
    [StringLength(128, MinimumLength = 8,
        ErrorMessage = "Mật khẩu phải có từ 8 đến 128 ký tự.")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng xác nhận mật khẩu mới.")]
    [Compare(nameof(NewPassword),
        ErrorMessage = "Mật khẩu xác nhận không khớp.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
