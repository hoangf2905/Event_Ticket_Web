using System.ComponentModel.DataAnnotations;

namespace EventGO.Application.Authentication.Dtos;

public sealed class UpdateProfileRequest
{
    [Required(ErrorMessage = "Vui lòng nhập họ tên.")]
    [StringLength(150, MinimumLength = 2,
        ErrorMessage = "Họ tên phải có từ 2 đến 150 ký tự.")]
    public string FullName { get; set; } = string.Empty;

    [StringLength(30)]
    [RegularExpression(@"^0\d{9,10}$",
        ErrorMessage = "Số điện thoại gồm 10–11 chữ số, bắt đầu bằng 0.")]
    public string? PhoneNumber { get; set; }
}
