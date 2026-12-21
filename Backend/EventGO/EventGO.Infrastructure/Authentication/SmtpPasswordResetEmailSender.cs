using EventGO.Application.Authentication;
using EventGO.Infrastructure.Email;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Authentication;

/// <summary>
/// Gửi liên kết đặt lại mật khẩu. Gửi thẳng qua SMTP (không qua EmailOutbox)
/// để liên kết không bị lưu trong CSDL. Liên kết dựng từ ResetUrl trong cấu
/// hình, không dựa vào Host header (OWASP), và chỉ chứa token, không chứa email.
/// </summary>
public sealed class SmtpPasswordResetEmailSender
    : IPasswordResetEmailSender
{
    private readonly PasswordResetEmailOptions _options;
    private readonly PasswordResetOptions _reset;
    private readonly IEmailTransport _transport;

    public SmtpPasswordResetEmailSender(
        IOptions<PasswordResetEmailOptions> options,
        IOptions<PasswordResetOptions> reset,
        IEmailTransport transport)
    {
        _options = options.Value;
        _reset = reset.Value;
        _transport = transport;
    }

    public async Task SendAsync(
        string recipientEmail,
        string resetToken,
        CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(_options.ResetUrl, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException(
                "Password reset email delivery is not configured.");
        }

        var separator = _options.ResetUrl.Contains('?') ? '&' : '?';
        var resetLink = string.Concat(
            _options.ResetUrl,
            separator,
            "token=",
            Uri.EscapeDataString(resetToken));
        var minutes = (int)Math.Round(_reset.TokenLifetime.TotalMinutes);

        var body = string.Join(
            Environment.NewLine,
            "Bạn (hoặc ai đó) đã yêu cầu đặt lại mật khẩu tài khoản EventGO.",
            "Mở liên kết sau để đặt mật khẩu mới:",
            resetLink,
            string.Empty,
            $"Liên kết chỉ dùng được một lần và hết hạn sau {minutes} phút.",
            "Nếu bạn không yêu cầu, hãy bỏ qua email này; mật khẩu của bạn không thay đổi.");

        await _transport.SendAsync(
            new OutgoingEmail(
                [recipientEmail],
                [],
                "Đặt lại mật khẩu EventGO",
                body),
            cancellationToken);
    }
}
