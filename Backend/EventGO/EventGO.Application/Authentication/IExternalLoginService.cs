using System.ComponentModel.DataAnnotations;
using EventGO.Application.Authentication.Dtos;

namespace EventGO.Application.Authentication;

/// <summary>Nhà cung cấp đã cấu hình; frontend thêm <c>state</c> rồi chuyển trình duyệt sang URL này.</summary>
public sealed record ExternalProviderResponse(string Provider, string AuthorizationUrl);

public sealed class ExternalLoginRequest
{
    [Required, StringLength(2048)]
    public string Code { get; set; } = string.Empty;
}

public sealed record ExternalLoginResult(AuthResponse? Response, string? ErrorCode = null)
{
    public const string ProviderUnavailableCode = "EXTERNAL_PROVIDER_UNAVAILABLE";
    public const string LoginFailedCode = "EXTERNAL_LOGIN_FAILED";
    public const string EmailMissingCode = "EXTERNAL_EMAIL_MISSING";
    public const string AccountExistsCode = "EXTERNAL_ACCOUNT_EXISTS";

    public static ExternalLoginResult Fail(string code) => new(null, code);
}

/// <summary>Đăng ký / đăng nhập bằng Google hoặc Facebook (luồng OAuth chuyển trang).</summary>
public interface IExternalLoginService
{
    IReadOnlyList<ExternalProviderResponse> GetProviders();

    Task<ExternalLoginResult> SignInAsync(
        string provider,
        string code,
        CancellationToken cancellationToken = default);
}
