using EventGO.Application.Events;
using EventGO.Infrastructure.Authentication;
using EventGO.Infrastructure.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Events;

/// <summary>
/// UC20 bước 5: báo cho nhân viên vừa được phân công soát vé qua email.
/// Email vào hàng đợi lưu bền, lỗi thì thử lại (NFR12). Chưa cấu hình SMTP thì
/// chỉ ghi log: nhân viên vẫn thấy sự kiện trong màn hình quét vé.
/// </summary>
public sealed class SmtpEventStaffNotifier : IEventStaffNotifier
{
    private static readonly TimeZoneInfo VietnamTime = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "SE Asia Standard Time" : "Asia/Ho_Chi_Minh");

    private readonly PasswordResetEmailOptions _smtp;
    private readonly EmailOutbox _outbox;
    private readonly ILogger<SmtpEventStaffNotifier> _logger;

    public SmtpEventStaffNotifier(
        IOptions<PasswordResetEmailOptions> smtp,
        EmailOutbox outbox,
        ILogger<SmtpEventStaffNotifier> logger)
    {
        _smtp = smtp.Value;
        _outbox = outbox;
        _logger = logger;
    }

    public async Task NotifyAssignedAsync(
        EventStaffAssignedNotification notification,
        CancellationToken cancellationToken = default)
    {
        if (!_smtp.IsSmtpConfigured())
        {
            _logger.LogInformation(
                "Chưa cấu hình SMTP: không gửi email phân công soát vé sự kiện \"{EventTitle}\".",
                notification.EventTitle);
            return;
        }

        if (string.IsNullOrWhiteSpace(notification.StaffEmail))
        {
            return;
        }

        try
        {
            await _outbox.EnqueueAsync(
                new OutgoingEmail(
                    [notification.StaffEmail],
                    [],
                    $"[EventGO] Bạn được phân công soát vé: {notification.EventTitle}",
                    BuildBody(notification)),
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(
                exception,
                "Không đưa được email phân công soát vé sự kiện \"{EventTitle}\" vào hàng đợi.",
                notification.EventTitle);
        }
    }

    public static string BuildBody(EventStaffAssignedNotification notification)
    {
        // BR15: hiển thị giờ Việt Nam.
        static string Format(DateTimeOffset value) =>
            TimeZoneInfo.ConvertTime(value, VietnamTime).ToString("HH:mm dd/MM/yyyy");

        var lines = new List<string>
        {
            $"Xin chào {notification.StaffName},",
            string.Empty,
            $"Bạn được phân công soát vé cho sự kiện \"{notification.EventTitle}\".",
            $"Thời gian: {Format(notification.StartsAt)} – {Format(notification.EndsAt)} (giờ Việt Nam)",
            $"Địa điểm: {notification.VenueName}, {notification.Address}"
        };

        if (!string.IsNullOrWhiteSpace(notification.Note))
        {
            lines.Add($"Ca/cổng phụ trách: {notification.Note}");
        }

        lines.Add(string.Empty);
        lines.Add("Đăng nhập EventGO và mở màn hình quét vé để bắt đầu check-in.");
        return string.Join(Environment.NewLine, lines);
    }
}
