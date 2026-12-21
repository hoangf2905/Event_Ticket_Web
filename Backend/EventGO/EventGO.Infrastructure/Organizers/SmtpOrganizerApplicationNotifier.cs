using System.Net;
using System.Net.Mail;
using EventGO.Application.Organizers;
using EventGO.Infrastructure.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Organizers;

/// <summary>
/// Gửi email kết quả duyệt yêu cầu Ban tổ chức tới người nộp (FR50).
/// Dùng chung cấu hình SMTP của PasswordResetEmail. Chưa cấu hình SMTP
/// hoặc gửi lỗi chỉ ghi log: người nộp vẫn xem được kết quả trong trang
/// tài khoản.
/// </summary>
public sealed class SmtpOrganizerApplicationNotifier : IOrganizerApplicationNotifier
{
    private readonly PasswordResetEmailOptions _smtp;
    private readonly ILogger<SmtpOrganizerApplicationNotifier> _logger;

    public SmtpOrganizerApplicationNotifier(
        IOptions<PasswordResetEmailOptions> smtp,
        ILogger<SmtpOrganizerApplicationNotifier> logger)
    {
        _smtp = smtp.Value;
        _logger = logger;
    }

    public async Task NotifyResultAsync(
        OrganizerApplicationResponse application,
        CancellationToken cancellationToken = default)
    {
        if (!_smtp.IsSmtpConfigured())
        {
            _logger.LogInformation(
                "Chưa cấu hình SMTP: kết quả duyệt yêu cầu Ban tổ chức {ApplicationId} " +
                "chỉ hiển thị trong trang tài khoản, không gửi email.",
                application.Id);
            return;
        }

        if (string.IsNullOrWhiteSpace(application.ApplicantEmail))
        {
            _logger.LogWarning(
                "Người nộp yêu cầu Ban tổ chức {ApplicationId} không có email.",
                application.Id);
            return;
        }

        try
        {
            var approved = application.Status == "Approved";
            using var message = new MailMessage
            {
                From = new MailAddress(_smtp.FromAddress, _smtp.FromName),
                Subject = approved
                    ? "[EventGO] Yêu cầu làm Ban tổ chức đã được duyệt"
                    : "[EventGO] Yêu cầu làm Ban tổ chức bị từ chối",
                Body = BuildBody(application, approved),
                IsBodyHtml = false
            };
            message.To.Add(application.ApplicantEmail);

            using var client = new SmtpClient(_smtp.Host, _smtp.Port)
            {
                EnableSsl = _smtp.EnableSsl
            };

            if (!string.IsNullOrWhiteSpace(_smtp.UserName))
            {
                client.Credentials = new NetworkCredential(
                    _smtp.UserName,
                    _smtp.Password);
            }

            await client.SendMailAsync(message, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(
                exception,
                "Không gửi được email kết quả duyệt yêu cầu Ban tổ chức {ApplicationId}.",
                application.Id);
        }
    }

    private static string BuildBody(OrganizerApplicationResponse application, bool approved)
    {
        var lines = new List<string>
        {
            $"Xin chào {application.ApplicantName},",
            string.Empty,
            approved
                ? $"Yêu cầu trở thành Ban tổ chức cho \"{application.OrganizationName}\" đã được duyệt."
                : $"Yêu cầu trở thành Ban tổ chức cho \"{application.OrganizationName}\" chưa được chấp nhận."
        };

        if (approved)
        {
            lines.Add($"Ghi chú của Admin: {application.ReviewNote}");
            lines.Add("Vui lòng đăng nhập lại để bắt đầu tạo và quản lý sự kiện.");
        }
        else
        {
            lines.Add($"Lý do: {application.ReviewNote}");
            lines.Add("Bạn có thể bổ sung thông tin và gửi lại yêu cầu trong trang tài khoản.");
        }

        return string.Join(Environment.NewLine, lines);
    }
}
