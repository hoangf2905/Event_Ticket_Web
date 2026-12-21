using System.Net;
using System.Net.Mail;
using System.Text;
using EventGO.Application.Events;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Authentication;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Events;

/// <summary>
/// Gửi email thông báo cho khách hàng có đơn Paid khi sự kiện thay đổi thông tin
/// quan trọng hoặc bị hủy. Dùng chung cấu hình SMTP của PasswordResetEmail và gửi
/// theo từng batch BCC để không lộ email giữa các khách hàng.
/// Chưa cấu hình SMTP hoặc gửi lỗi chỉ ghi log warning, không làm fail API.
/// </summary>
public sealed class SmtpEventChangeNotifier : IEventChangeNotifier
{
    private const int BatchSize = 50;

    private readonly EventGoDbContext _dbContext;
    private readonly PasswordResetEmailOptions _smtp;
    private readonly ILogger<SmtpEventChangeNotifier> _logger;

    public SmtpEventChangeNotifier(
        EventGoDbContext dbContext,
        IOptions<PasswordResetEmailOptions> smtp,
        ILogger<SmtpEventChangeNotifier> logger)
    {
        _dbContext = dbContext;
        _smtp = smtp.Value;
        _logger = logger;
    }

    public async Task NotifyEventCancelledAsync(
        EventCancelledNotification notification,
        CancellationToken cancellationToken = default)
    {
        var recipients = await GetDistinctBuyerEmailsAsync(notification.EventId, cancellationToken);
        if (recipients.Count == 0)
        {
            return;
        }

        if (!_smtp.IsSmtpConfigured())
        {
            _logger.LogInformation(
                "Chưa cấu hình SMTP: bỏ qua gửi email hủy sự kiện {EventId} tới {Count} khách hàng.",
                notification.EventId,
                recipients.Count);
            return;
        }

        var subject = $"[EventGO] Thông báo hủy sự kiện: {notification.Title}";
        var body = BuildCancelledBody(notification);
        await SendBccBatchesAsync(notification.EventId, recipients, subject, body, "hủy sự kiện", cancellationToken);
    }

    public async Task NotifyEventUpdatedAsync(
        EventUpdatedNotification notification,
        CancellationToken cancellationToken = default)
    {
        var recipients = await GetDistinctBuyerEmailsAsync(notification.EventId, cancellationToken);
        if (recipients.Count == 0)
        {
            return;
        }

        if (!_smtp.IsSmtpConfigured())
        {
            _logger.LogInformation(
                "Chưa cấu hình SMTP: bỏ qua gửi email cập nhật sự kiện {EventId} tới {Count} khách hàng.",
                notification.EventId,
                recipients.Count);
            return;
        }

        var subject = $"[EventGO] Cập nhật thông tin sự kiện: {notification.Current.Title}";
        var body = BuildUpdatedBody(notification);
        await SendBccBatchesAsync(notification.EventId, recipients, subject, body, "cập nhật sự kiện", cancellationToken);
    }

    public async Task<List<string>> GetDistinctBuyerEmailsAsync(
        Guid eventId,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from order in _dbContext.Orders.AsNoTracking()
            join user in _dbContext.Users.AsNoTracking()
                on order.UserId equals user.Id into userJoin
            from user in userJoin.DefaultIfEmpty()
            where order.EventId == eventId && order.Status == OrderStatus.Paid
            select new
            {
                order.CustomerEmail,
                UserEmail = user != null ? user.Email : null
            }
        ).ToListAsync(cancellationToken);

        return rows
            .Select(x => !string.IsNullOrWhiteSpace(x.CustomerEmail)
                ? x.CustomerEmail.Trim()
                : x.UserEmail?.Trim())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task SendBccBatchesAsync(
        Guid eventId,
        List<string> recipients,
        string subject,
        string body,
        string actionLabel,
        CancellationToken cancellationToken)
    {
        foreach (var batch in recipients.Chunk(BatchSize))
        {
            try
            {
                using var message = new MailMessage
                {
                    From = new MailAddress(_smtp.FromAddress, _smtp.FromName),
                    Subject = subject,
                    Body = body,
                    IsBodyHtml = false
                };

                // Gửi BCC theo từng lô để khách hàng không thấy email của nhau.
                message.To.Add(new MailAddress(_smtp.FromAddress, _smtp.FromName));
                foreach (var email in batch)
                {
                    message.Bcc.Add(email);
                }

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
                _logger.LogWarning(
                    exception,
                    "Không gửi được email thông báo {ActionLabel} cho sự kiện {EventId} (batch {BatchCount} người nhận).",
                    actionLabel,
                    eventId,
                    batch.Length);
            }
        }
    }

    private static string BuildCancelledBody(EventCancelledNotification notification)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Xin chào,");
        sb.AppendLine();
        sb.AppendLine($"Sự kiện \"{notification.Title}\" mà bạn đã mua vé trên EventGO đã bị hủy.");
        sb.AppendLine();
        sb.AppendLine($"- Thời gian dự kiến: {FormatTime(notification.StartsAt)} – {FormatTime(notification.EndsAt)}");
        sb.AppendLine($"- Địa điểm: {notification.VenueName}, {notification.Address}, {notification.City}");
        sb.AppendLine($"- Lý do hủy: {notification.Reason}");
        sb.AppendLine();
        sb.AppendLine("Nếu bạn cần hỗ trợ về đơn hàng hoặc vé đã mua, vui lòng liên hệ đội ngũ CSKH EventGO.");
        return sb.ToString();
    }

    private static string BuildUpdatedBody(EventUpdatedNotification notification)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Xin chào,");
        sb.AppendLine();
        sb.AppendLine($"Sự kiện \"{notification.Current.Title}\" mà bạn đã mua vé trên EventGO vừa cập nhật một số thông tin quan trọng:");
        sb.AppendLine();

        var prev = notification.Previous;
        var curr = notification.Current;

        if (!string.Equals(prev.Title, curr.Title, StringComparison.Ordinal))
        {
            sb.AppendLine($"- Tên sự kiện: \"{prev.Title}\" → \"{curr.Title}\"");
        }

        if (prev.StartsAt != curr.StartsAt)
        {
            sb.AppendLine($"- Thời gian bắt đầu: {FormatTime(prev.StartsAt)} → {FormatTime(curr.StartsAt)}");
        }

        if (prev.EndsAt != curr.EndsAt)
        {
            sb.AppendLine($"- Thời gian kết thúc: {FormatTime(prev.EndsAt)} → {FormatTime(curr.EndsAt)}");
        }

        if (!string.Equals(prev.VenueName, curr.VenueName, StringComparison.Ordinal))
        {
            sb.AppendLine($"- Tên địa điểm: {prev.VenueName} → {curr.VenueName}");
        }

        if (!string.Equals(prev.Address, curr.Address, StringComparison.Ordinal))
        {
            sb.AppendLine($"- Địa chỉ: {prev.Address} → {curr.Address}");
        }

        if (!string.Equals(prev.City, curr.City, StringComparison.Ordinal))
        {
            sb.AppendLine($"- Thành phố: {prev.City} → {curr.City}");
        }

        sb.AppendLine();
        sb.AppendLine("Vui lòng kiểm tra lại thông tin sự kiện trước khi tham dự.");
        return sb.ToString();
    }

    private static string FormatTime(DateTimeOffset time) =>
        time.ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm · dd/MM/yyyy");
}
