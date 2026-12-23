using System.ComponentModel.DataAnnotations;

namespace EventGO.Application.Authentication.Dtos;

public sealed class ConfirmEmailRequest
{
    // Token trong liên kết email tự xác định tài khoản; không cần email.
    [Required(ErrorMessage = "Vui lòng cung cấp mã xác nhận email.")]
    [StringLength(128)]
    public string Token { get; set; } = string.Empty;
}
