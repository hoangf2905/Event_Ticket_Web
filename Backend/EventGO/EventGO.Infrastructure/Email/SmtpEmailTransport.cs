using System.Net;
using System.Net.Mail;
using EventGO.Infrastructure.Authentication;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Email;

/// <summary>Gửi qua SMTP theo cấu hình PasswordResetEmail (dùng chung của dự án).</summary>
public sealed class SmtpEmailTransport : IEmailTransport
{
    private readonly PasswordResetEmailOptions _smtp;

    public SmtpEmailTransport(IOptions<PasswordResetEmailOptions> smtp)
    {
        _smtp = smtp.Value;
    }

    public async Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken = default)
    {
        if (!_smtp.IsSmtpConfigured())
        {
            throw new InvalidOperationException("Chưa cấu hình SMTP (PasswordResetEmail).");
        }

        using var message = new MailMessage
        {
            From = new MailAddress(_smtp.FromAddress, _smtp.FromName),
            Subject = email.Subject,
            Body = email.Body,
            IsBodyHtml = false
        };

        foreach (var address in email.To)
        {
            message.To.Add(address);
        }

        foreach (var address in email.Bcc)
        {
            message.Bcc.Add(address);
        }

        // Email chỉ có BCC: gửi tới chính hộp thư hệ thống để người nhận không thấy nhau.
        if (message.To.Count == 0)
        {
            message.To.Add(new MailAddress(_smtp.FromAddress, _smtp.FromName));
        }

        using var client = new SmtpClient(_smtp.Host, _smtp.Port)
        {
            EnableSsl = _smtp.EnableSsl
        };

        if (!string.IsNullOrWhiteSpace(_smtp.UserName))
        {
            client.Credentials = new NetworkCredential(_smtp.UserName, _smtp.Password);
        }

        await client.SendMailAsync(message, cancellationToken);
    }
}
