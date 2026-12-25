using EventGO.Application.Authentication;
using EventGO.Infrastructure.Email;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Authentication;

/// <summary>
/// Gửi liên kết xác nhận email. Gửi thẳng qua SMTP (không qua EmailOutbox) để
/// liên kết không bị lưu trong CSDL. Liên kết dựng từ ConfirmUrl trong cấu
/// hình, không dựa vào Host header, và chỉ chứa token.
/// </summary>
public sealed class SmtpEmailConfirmationSender : IEmailConfirmationSender
{
    private readonly EmailConfirmationOptions _options;
    private readonly IEmailTransport _transport;

    public SmtpEmailConfirmationSender(
        IOptions<EmailConfirmationOptions> options,
        IEmailTransport transport)
    {
        _options = options.Value;
        _transport = transport;
    }

    public async Task SendAsync(
        string recipientEmail,
        string token,
        CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(_options.ConfirmUrl, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException(
                "Email confirmation delivery is not configured.");
        }

        var separator = _options.ConfirmUrl.Contains('?') ? '&' : '?';
        var link = string.Concat(
            _options.ConfirmUrl,
            separator,
            "token=",
            Uri.EscapeDataString(token));
        var hours = (int)Math.Round(_options.TokenLifetime.TotalHours);

        var body = string.Join(
            Environment.NewLine,
            "Cảm ơn bạn đã đăng ký tài khoản EventGO.",
            "Mở liên kết sau để xác nhận email và kích hoạt tài khoản:",
            link,
            string.Empty,
            $"Liên kết chỉ dùng được một lần và hết hạn sau {hours} giờ.",
            "Nếu bạn không đăng ký, hãy bỏ qua email này; tài khoản sẽ không được kích hoạt.");

        await _transport.SendAsync(
            new OutgoingEmail(
                [recipientEmail],
                [],
                "Xác nhận email đăng ký EventGO",
                body),
            cancellationToken);
    }
}
