using EventGO.Application.Authentication.Dtos;

namespace EventGO.Application.Authentication;

/// <summary>
/// Kết quả đăng nhập. Response null: thất bại; ErrorCode khác null khi mật khẩu
/// đúng nhưng tài khoản chưa dùng được (vd. EMAIL_NOT_CONFIRMED), còn lại là
/// sai thông tin đăng nhập.
/// </summary>
public sealed record LoginResult(AuthResponse? Response, string? ErrorCode = null)
{
    public const string EmailNotConfirmedCode = "EMAIL_NOT_CONFIRMED";
}

/// <summary>Đăng ký thành công; EmailConfirmationRequired: phải bấm link trong email (FR07).</summary>
public sealed record RegistrationResult(bool EmailConfirmationRequired);
