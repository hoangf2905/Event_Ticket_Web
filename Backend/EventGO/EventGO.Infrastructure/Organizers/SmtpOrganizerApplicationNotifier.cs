using EventGO.Application.Organizers;
using EventGO.Infrastructure.Authentication;
using EventGO.Infrastructure.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Organizers;

/// <summary>
/// Báo kết quả duyệt yêu cầu Ban tổ chức tới người nộp qua email (FR50).
/// Email vào hàng đợi lưu bền và được tác vụ nền gửi, lỗi thì thử lại (NFR12).
/// Chưa cấu hình SMTP thì chỉ ghi log: người nộp vẫn xem kết quả trong trang
/// tài khoản.
/// </summary>
public sealed class SmtpOrganizerApplicationNotifier : IOrganizerApplicationNotifier
{
    private readonly PasswordResetEmailOptions _smtp;
    private readonly EmailOutbox _outbox;
    private readonly ILogger<SmtpOrganizerApplicationNotifier> _logger;

    public SmtpOrganizerApplicationNotifier(
        IOptions<PasswordResetEmailOptions> smtp,
        EmailOutbox outbox,
        ILogger<SmtpOrganizerApplicationNotifier> logger)
    {
        _smtp = smtp.Value;
        _outbox = outbox;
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
            await _outbox.EnqueueAsync(
                new OutgoingEmail(
                    [application.ApplicantEmail],
                    [],
                    approved
                        ? "[EventGO] Yêu cầu làm Ban tổ chức đã được duyệt"
                        : "[EventGO] Yêu cầu làm Ban tổ chức bị từ chối",
                    BuildBody(application, approved)),
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(
                exception,
                "Không đưa được email kết quả duyệt yêu cầu Ban tổ chức {ApplicationId} vào hàng đợi.",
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
