using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using EventGO.Application.Payments;
using EventGO.Infrastructure.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QRCoder;

namespace EventGO.Infrastructure.Payments;

/// <summary>
/// Gửi email xác nhận đặt vé kèm mã vé và ảnh QR PNG nhúng inline (CID).
/// Dùng chung cấu hình SMTP của PasswordResetEmail.
/// Chưa cấu hình SMTP hoặc gửi lỗi chỉ ghi log warning: không làm fail thanh toán
/// và tuyệt đối không ghi log QrToken.
/// </summary>
public sealed class SmtpTicketEmailSender : ITicketEmailSender
{
    private readonly PasswordResetEmailOptions _smtp;
    private readonly ILogger<SmtpTicketEmailSender> _logger;

    public SmtpTicketEmailSender(
        IOptions<PasswordResetEmailOptions> smtp,
        ILogger<SmtpTicketEmailSender> logger)
    {
        _smtp = smtp.Value;
        _logger = logger;
    }

    public async Task SendOrderConfirmationAsync(
        OrderTicketEmailNotification notification,
        CancellationToken cancellationToken = default)
    {
        if (!_smtp.IsSmtpConfigured())
        {
            _logger.LogInformation(
                "Chưa cấu hình SMTP: bỏ qua gửi email xác nhận vé cho đơn {OrderCode}.",
                notification.OrderCode);
            return;
        }

        if (string.IsNullOrWhiteSpace(notification.RecipientEmail))
        {
            _logger.LogWarning(
                "Đơn {OrderCode} không có email người nhận, bỏ qua gửi email xác nhận vé.",
                notification.OrderCode);
            return;
        }

        var streams = new List<MemoryStream>();
        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(_smtp.FromAddress, _smtp.FromName),
                Subject = $"[EventGO] Xác nhận đặt vé: {notification.EventTitle} ({notification.OrderCode})"
            };
            message.To.Add(notification.RecipientEmail);

            var plainText = BuildPlainTextBody(notification);
            var plainView = AlternateView.CreateAlternateViewFromString(
                plainText,
                Encoding.UTF8,
                MediaTypeNames.Text.Plain);
            message.AlternateViews.Add(plainView);

            var html = BuildHtmlBody(notification, streams, out var linkedResources);
            var htmlView = AlternateView.CreateAlternateViewFromString(
                html,
                Encoding.UTF8,
                MediaTypeNames.Text.Html);
            foreach (var resource in linkedResources)
            {
                htmlView.LinkedResources.Add(resource);
            }
            message.AlternateViews.Add(htmlView);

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
            _logger.LogInformation(
                "Đã gửi email xác nhận vé cho đơn {OrderCode} ({TicketCount} vé).",
                notification.OrderCode,
                notification.Tickets.Count);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(
                exception,
                "Không gửi được email xác nhận vé cho đơn {OrderCode}.",
                notification.OrderCode);
        }
        finally
        {
            foreach (var stream in streams)
            {
                stream.Dispose();
            }
        }
    }

    private static string BuildPlainTextBody(OrderTicketEmailNotification notification)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Xin chào {notification.CustomerName},");
        sb.AppendLine();
        sb.AppendLine("Cảm ơn bạn đã đặt vé trên EventGO! Dưới đây là thông tin đơn hàng của bạn:");
        sb.AppendLine($"- Mã đơn hàng: {notification.OrderCode}");
        sb.AppendLine($"- Sự kiện: {notification.EventTitle}");
        sb.AppendLine($"- Thời gian: {FormatEventTime(notification.EventStartsAt)}");
        sb.AppendLine($"- Địa điểm: {notification.VenueName}, {notification.City}");
        sb.AppendLine($"- Tổng thanh toán: {FormatAmount(notification.TotalAmount, notification.Currency)}");
        sb.AppendLine();
        sb.AppendLine($"Danh sách vé ({notification.Tickets.Count} vé):");
        foreach (var ticket in notification.Tickets)
        {
            sb.AppendLine($"- Mã vé: {ticket.TicketCode} | Hạng vé: {ticket.TicketTypeName}");
        }
        sb.AppendLine();
        sb.AppendLine("Vui lòng mở email ở chế độ HTML hoặc truy cập mục \"Vé của tôi\" trên EventGO để xuất trình mã QR khi check-in.");
        return sb.ToString();
    }

    private static string BuildHtmlBody(
        OrderTicketEmailNotification notification,
        List<MemoryStream> streams,
        out List<LinkedResource> linkedResources)
    {
        linkedResources = new List<LinkedResource>();
        static string enc(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
        var sb = new StringBuilder();

        sb.Append("<!DOCTYPE html><html lang=\"vi\"><body style=\"font-family:Arial,Helvetica,sans-serif;background:#f4f6f8;margin:0;padding:24px;color:#1f2937;\">");
        sb.Append("<div style=\"max-width:600px;margin:0 auto;background:#ffffff;border-radius:12px;overflow:hidden;border:1px solid #e5e7eb;\">");
        sb.Append("<div style=\"background:#0f172a;color:#ffffff;padding:20px 24px;\">");
        sb.Append("<h1 style=\"margin:0;font-size:20px;color:#10b981;\">EventGO</h1>");
        sb.Append("<p style=\"margin:6px 0 0;font-size:14px;color:#cbd5e1;\">Xác nhận đặt vé thành công</p>");
        sb.Append("</div>");
        sb.Append("<div style=\"padding:24px;\">");
        sb.Append($"<p style=\"margin:0 0 12px;font-size:14px;\">Xin chào <strong>{enc(notification.CustomerName)}</strong>,</p>");
        sb.Append("<p style=\"margin:0 0 16px;font-size:14px;color:#4b5563;\">Vé điện tử của bạn đã được phát hành. Vui lòng xuất trình mã QR bên dưới cho nhân viên soát vé tại cổng check-in.</p>");

        sb.Append("<div style=\"background:#f8fafc;border:1px solid #e2e8f0;border-radius:8px;padding:16px;margin-bottom:20px;font-size:13px;line-height:1.6;\">");
        sb.Append($"<div><strong>Mã đơn hàng:</strong> <span style=\"font-family:monospace;\">{enc(notification.OrderCode)}</span></div>");
        sb.Append($"<div><strong>Sự kiện:</strong> {enc(notification.EventTitle)}</div>");
        sb.Append($"<div><strong>Thời gian:</strong> {enc(FormatEventTime(notification.EventStartsAt))}</div>");
        sb.Append($"<div><strong>Địa điểm:</strong> {enc(notification.VenueName)}, {enc(notification.City)}</div>");
        sb.Append($"<div><strong>Tổng thanh toán:</strong> <strong style=\"color:#059669;\">{enc(FormatAmount(notification.TotalAmount, notification.Currency))}</strong></div>");
        sb.Append("</div>");

        sb.Append($"<h2 style=\"font-size:15px;margin:0 0 12px;\">Danh sách vé của bạn ({notification.Tickets.Count} vé)</h2>");

        for (var i = 0; i < notification.Tickets.Count; i++)
        {
            var ticket = notification.Tickets[i];
            var contentId = $"ticket-qr-{i}";
            var pngBytes = GenerateQrPng(ticket.QrToken);
            var stream = new MemoryStream(pngBytes);
            streams.Add(stream);
            var resource = new LinkedResource(stream, "image/png")
            {
                ContentId = contentId,
                TransferEncoding = TransferEncoding.Base64
            };
            linkedResources.Add(resource);

            sb.Append("<div style=\"border:1px solid #e5e7eb;border-radius:10px;padding:16px;margin-bottom:12px;text-align:center;\">");
            sb.Append($"<div style=\"font-size:14px;font-weight:bold;color:#111827;\">{enc(ticket.TicketTypeName)}</div>");
            sb.Append($"<div style=\"font-family:monospace;font-size:13px;color:#059669;margin:4px 0 12px;\">Mã vé: {enc(ticket.TicketCode)}</div>");
            sb.Append($"<img src=\"cid:{contentId}\" alt=\"QR vé {enc(ticket.TicketCode)}\" width=\"180\" height=\"180\" style=\"display:inline-block;border:1px solid #e5e7eb;border-radius:6px;padding:6px;background:#ffffff;\" />");
            sb.Append("</div>");
        }

        sb.Append("<p style=\"font-size:12px;color:#6b7280;margin:20px 0 0;\">Lưu ý: Không chia sẻ mã QR này cho người khác. Bạn cũng có thể xem lại vé tại mục \"Vé của tôi\" trên EventGO.</p>");
        sb.Append("</div></div></body></html>");

        return sb.ToString();
    }

    private static byte[] GenerateQrPng(string qrToken)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(qrToken, QRCodeGenerator.ECCLevel.H);
        using var qrCode = new PngByteQRCode(data);
        return qrCode.GetGraphic(8);
    }

    private static string FormatEventTime(DateTimeOffset startsAt)
    {
        var vnTime = startsAt.ToOffset(TimeSpan.FromHours(7));
        return vnTime.ToString("HH:mm · dd/MM/yyyy");
    }

    private static string FormatAmount(decimal amount, string currency)
    {
        if (amount <= 0)
        {
            return "Miễn phí";
        }

        return string.Equals(currency, "VND", StringComparison.OrdinalIgnoreCase)
            ? $"{amount:#,0}đ"
            : $"{amount:#,0.##} {currency}";
    }
}
