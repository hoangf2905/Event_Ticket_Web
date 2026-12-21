namespace EventGO.Infrastructure.Authentication;

public sealed class PasswordResetEmailOptions
{
    public const string SectionName = "PasswordResetEmail";

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 587;

    public bool EnableSsl { get; set; } = true;

    public string UserName { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = "EventGO";

    public string ResetUrl { get; set; } = string.Empty;

    /// <summary>
    /// Liên kết đặt lại phải là HTTPS (OWASP); chỉ môi trường Development được
    /// dùng http (vd. http://localhost:5173). Để trống: chưa cấu hình, hợp lệ.
    /// </summary>
    public static bool IsAllowedResetUrl(string? url, bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.Scheme == Uri.UriSchemeHttps
            || (isDevelopment && uri.Scheme == Uri.UriSchemeHttp);
    }

    public bool IsConfigured() =>
        IsSmtpConfigured()
        && Uri.TryCreate(ResetUrl, UriKind.Absolute, out _);

    // Đủ thông tin để gửi email nói chung (không cần ResetUrl).
    // Dùng chung cho các email hệ thống khác, vd: báo Admin duyệt sự kiện.
    public bool IsSmtpConfigured() =>
        !string.IsNullOrWhiteSpace(Host)
        && Port is > 0 and <= 65535
        && !string.IsNullOrWhiteSpace(FromAddress);
}
