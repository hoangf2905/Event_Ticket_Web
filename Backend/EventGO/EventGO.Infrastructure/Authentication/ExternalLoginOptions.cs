using System.Text.RegularExpressions;

namespace EventGO.Infrastructure.Authentication;

/// <summary>
/// Đăng nhập Google/Facebook. Bí mật đặt trong user-secrets hoặc biến môi trường.
/// Nhà cung cấp chỉ bật khi đủ id, secret và <see cref="RedirectBaseUrl"/>.
/// </summary>
public sealed partial class ExternalLoginOptions
{
    public const string SectionName = "ExternalLogin";
    public const string GoogleProvider = "google";
    public const string FacebookProvider = "facebook";

    /// <summary>Trang callback của frontend, vd. http://localhost:5173/auth/callback; backend nối thêm /google, /facebook.</summary>
    public string? RedirectBaseUrl { get; set; }

    public GoogleLoginOptions Google { get; set; } = new();

    public FacebookLoginOptions Facebook { get; set; } = new();

    public string RedirectUriFor(string provider) =>
        $"{RedirectBaseUrl!.TrimEnd('/')}/{provider}";

    public bool IsEnabled(string provider) =>
        !string.IsNullOrWhiteSpace(RedirectBaseUrl)
        && provider switch
        {
            GoogleProvider => !string.IsNullOrWhiteSpace(Google.ClientId)
                && !string.IsNullOrWhiteSpace(Google.ClientSecret),
            FacebookProvider => !string.IsNullOrWhiteSpace(Facebook.AppId)
                && !string.IsNullOrWhiteSpace(Facebook.AppSecret),
            _ => false
        };

    public bool HasValidGraphApiVersion() =>
        GraphApiVersionPattern().IsMatch(Facebook.GraphApiVersion ?? string.Empty);

    [GeneratedRegex(@"^v\d{1,3}\.\d{1,3}$")]
    private static partial Regex GraphApiVersionPattern();
}

public sealed class GoogleLoginOptions
{
    public string? ClientId { get; set; }

    public string? ClientSecret { get; set; }
}

public sealed class FacebookLoginOptions
{
    public string? AppId { get; set; }

    public string? AppSecret { get; set; }

    public string GraphApiVersion { get; set; } = "v23.0";
}
