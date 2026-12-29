using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EventGO.Application.Payments;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using EventGO.Infrastructure.Tickets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Payments;

public sealed partial class SePayWebhookService : ISePayWebhookService
{
    private const int MaxProviderTransactionIdLength = 150;
    private const int MaxPaymentReferenceLength = 100;
    private const string DefaultCurrency = "VND";

    private readonly EventGoDbContext _dbContext;
    private readonly IPaymentCompletionService _completionService;
    private readonly ITicketEmailSender _ticketEmailSender;
    private readonly TicketQrTokens _qrTokens;
    private readonly TimeProvider _timeProvider;
    private readonly SePayOptions _options;
    private readonly ILogger<SePayWebhookService> _logger;

    public SePayWebhookService(
        EventGoDbContext dbContext,
        IPaymentCompletionService completionService,
        ITicketEmailSender ticketEmailSender,
        TicketQrTokens qrTokens,
        TimeProvider timeProvider,
        IOptions<SePayOptions> options,
        ILogger<SePayWebhookService> logger)
    {
        _dbContext = dbContext;
        _completionService = completionService;
        _ticketEmailSender = ticketEmailSender;
        _qrTokens = qrTokens;
        _timeProvider = timeProvider;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<SePayWebhookResult> HandleWebhookAsync(
        SePayWebhookRequest payload,
        string? authorizationHeader,
        CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured())
        {
            _logger.LogWarning("Nhận SePay webhook nhưng chưa cấu hình SePay:ApiKey.");
            return Fail(503, "Chưa cấu hình SePay:ApiKey trên máy chủ.");
        }

        if (!VerifyApiKeyHeader(authorizationHeader, _options.ApiKey))
        {
            _logger.LogWarning("SePay webhook có Authorization header không hợp lệ.");
            return Fail(401, "API key không hợp lệ.");
        }

        // Chỉ xử lý giao dịch tiền vào; tiền ra trả 200 để SePay không retry.
        if (!string.Equals(payload.TransferType?.Trim(), "in", StringComparison.OrdinalIgnoreCase))
        {
            return Ok("Bỏ qua giao dịch không phải tiền vào.");
        }

        // Nếu có cấu hình số tài khoản nhận (MB), bỏ qua giao dịch từ tài khoản khác.
        if (!string.IsNullOrWhiteSpace(_options.AccountNumber)
            && !string.Equals(
                NormalizeDigitsAndLetters(payload.AccountNumber),
                NormalizeDigitsAndLetters(_options.AccountNumber),
                StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(
                "Bỏ qua SePay webhook không khớp số tài khoản nhận. SePayId={SePayId}",
                payload.Id);
            return Ok("Bỏ qua giao dịch không khớp số tài khoản nhận.");
        }

        if (payload.TransferAmount <= 0)
        {
            return Fail(400, "Số tiền giao dịch không hợp lệ.");
        }

        var providerTxId = BuildProviderTransactionId(payload.Id, payload.ReferenceCode);

        // Idempotency: nếu mã giao dịch này đã được ghi nhận thành công trước đó thì trả 200 ngay.
        var alreadyProcessed = await _dbContext.Payments.AsNoTracking()
            .AnyAsync(
                p => p.ProviderTransactionId == providerTxId
                    && p.Status == PaymentStatus.Succeeded,
                cancellationToken);
        if (alreadyProcessed)
        {
            return Ok("Giao dịch đã được xử lý trước đó.");
        }

        // Tách mã đơn EGO-... từ code / content / description (chịu được việc app ngân hàng bỏ dấu '-').
        var orderCode = ExtractOrderCode(payload.Code, payload.Content, payload.Description);
        if (orderCode is null)
        {
            _logger.LogInformation(
                "SePay webhook không chứa mã đơn hàng EventGO (vd. gửi thử). SePayId={SePayId}",
                payload.Id);
            return Ok("Không tìm thấy mã đơn hàng EventGO trong nội dung, bỏ qua.");
        }

        var order = await _dbContext.Orders
            .SingleOrDefaultAsync(o => o.OrderCode == orderCode, cancellationToken);
        if (order is null)
        {
            _logger.LogWarning(
                "SePay webhook khớp cú pháp {OrderCode} nhưng không có trong CSDL. SePayId={SePayId}",
                orderCode,
                payload.Id);
            return Ok("Không tìm thấy đơn hàng tương ứng, bỏ qua.");
        }

        if (order.Status == OrderStatus.Paid)
        {
            return Ok("Đơn hàng đã được thanh toán trước đó.");
        }

        if (order.Status != OrderStatus.PendingPayment)
        {
            _logger.LogWarning(
                "SePay webhook nhận tiền cho đơn {OrderCode} ở trạng thái {Status}. SePayId={SePayId}",
                order.OrderCode,
                order.Status,
                payload.Id);
            return Ok("Đơn hàng không còn ở trạng thái chờ thanh toán, cần đối soát thủ công.");
        }

        if (!string.Equals(order.Currency, DefaultCurrency, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(
                "SePay webhook bỏ qua đơn {OrderCode} vì khác tiền tệ ({Currency}).",
                order.OrderCode,
                order.Currency);
            return Ok("Đơn hàng không sử dụng tiền tệ VND.");
        }

        var receivedAmount = decimal.Round(payload.TransferAmount, 0, MidpointRounding.AwayFromZero);
        var expectedAmount = decimal.Round(order.TotalAmount, 0, MidpointRounding.AwayFromZero);
        if (receivedAmount < expectedAmount)
        {
            _logger.LogWarning(
                "SePay webhook nhận thiếu tiền cho {OrderCode}: nhận {Received}đ / cần {Expected}đ. SePayId={SePayId}",
                order.OrderCode,
                receivedAmount,
                expectedAmount,
                payload.Id);
            return Ok("Số tiền chuyển khoản nhỏ hơn giá trị đơn hàng, cần đối soát thủ công.");
        }

        if (receivedAmount > expectedAmount)
        {
            _logger.LogWarning(
                "SePay webhook nhận dư tiền cho {OrderCode}: nhận {Received}đ / cần {Expected}đ. SePayId={SePayId}",
                order.OrderCode,
                receivedAmount,
                expectedAmount,
                payload.Id);
        }

        var payment = await _dbContext.Payments
            .Where(p => p.OrderId == order.Id && p.Status == PaymentStatus.Pending)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (payment is null)
        {
            var paymentReference = providerTxId.Length > MaxPaymentReferenceLength
                ? providerTxId[..MaxPaymentReferenceLength]
                : providerTxId;
            payment = new Payment
            {
                OrderId = order.Id,
                Provider = _options.ProviderName,
                PaymentReference = paymentReference,
                Amount = order.TotalAmount,
                Currency = order.Currency,
                Status = PaymentStatus.Pending,
                CreatedAt = _timeProvider.GetUtcNow()
            };
            _dbContext.Payments.Add(payment);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var completion = await _completionService.CompleteVerifiedPaymentAsync(
            payment.Id,
            providerTxId,
            cancellationToken);

        if (completion.Error == PaymentCompletionError.None)
        {
            if (!completion.AlreadyCompleted)
            {
                await TrySendOrderConfirmationEmailAsync(order.Id, cancellationToken);
            }

            _logger.LogInformation(
                "SePay webhook hoàn tất thanh toán và xuất vé cho Order={OrderCode}, SePayId={SePayId}",
                order.OrderCode,
                payload.Id);
            return Ok("Đã xác nhận thanh toán và phát hành vé.");
        }

        if (completion.Error is PaymentCompletionError.LatePaymentPolicyUndefined
            or PaymentCompletionError.ReservationNotActive)
        {
            _logger.LogWarning(
                "SePay webhook nhận tiền trễ cho Order={OrderCode} ({Error}). SePayId={SePayId}",
                order.OrderCode,
                completion.Error,
                payload.Id);
            return Ok("Đã nhận giao dịch nhưng đơn hàng hoặc phiên giữ vé đã hết hạn, cần đối soát thủ công.");
        }

        _logger.LogError(
            "SePay webhook lỗi hoàn tất đơn {OrderCode}: {Error}. SePayId={SePayId}",
            order.OrderCode,
            completion.Error,
            payload.Id);
        return Fail(500, "Tạm thời chưa hoàn tất được thanh toán, vui lòng thử lại.");
    }

    internal static bool VerifyApiKeyHeader(string? authorizationHeader, string expectedApiKey)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader) || string.IsNullOrWhiteSpace(expectedApiKey))
        {
            return false;
        }

        const string prefix = "Apikey ";
        var trimmedHeader = authorizationHeader.Trim();
        if (!trimmedHeader.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var actualKey = trimmedHeader[prefix.Length..].Trim();
        var actualBytes = Encoding.UTF8.GetBytes(actualKey);
        var expectedBytes = Encoding.UTF8.GetBytes(expectedApiKey.Trim());

        return actualBytes.Length == expectedBytes.Length
            && CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    internal static string? ExtractOrderCode(params string?[] sources)
    {
        foreach (var source in sources)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                continue;
            }

            var normalized = NormalizeDigitsAndLetters(source).ToUpperInvariant();
            var match = EgoOrderCodePattern().Match(normalized);
            if (match.Success)
            {
                return $"EGO-{match.Groups[1].Value.ToLowerInvariant()}";
            }
        }

        return null;
    }

    private static string BuildProviderTransactionId(long sePayId, string? referenceCode)
    {
        var rawRef = string.IsNullOrWhiteSpace(referenceCode)
            ? string.Empty
            : new string(referenceCode.Trim().Where(c => c is >= '!' and <= '~').ToArray());
        var combined = string.IsNullOrEmpty(rawRef)
            ? $"SEPAY-{sePayId}"
            : $"SEPAY-{sePayId}-{rawRef}";
        return combined.Length > MaxProviderTransactionIdLength
            ? combined[..MaxProviderTransactionIdLength]
            : combined;
    }

    private static string NormalizeDigitsAndLetters(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (char.IsAsciiLetterOrDigit(ch))
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    private async Task TrySendOrderConfirmationEmailAsync(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        try
        {
            var header = await (
                from order in _dbContext.Orders.AsNoTracking()
                join evt in _dbContext.Events.AsNoTracking() on order.EventId equals evt.Id
                where order.Id == orderId
                select new
                {
                    order.Id,
                    order.OrderCode,
                    order.CustomerEmail,
                    order.CustomerName,
                    order.TotalAmount,
                    order.Currency,
                    EventTitle = evt.Title,
                    EventStartsAt = evt.StartsAt,
                    evt.VenueName,
                    evt.City
                }
            ).SingleOrDefaultAsync(cancellationToken);

            if (header is null)
            {
                return;
            }

            var tickets = await (
                from orderItem in _dbContext.OrderItems.AsNoTracking()
                join ticket in _dbContext.Tickets.AsNoTracking() on orderItem.Id equals ticket.OrderItemId
                where orderItem.OrderId == orderId
                orderby orderItem.TicketTypeName, ticket.TicketCode
                select new
                {
                    ticket.Id,
                    ticket.TicketCode,
                    orderItem.TicketTypeName
                }
            ).ToListAsync(cancellationToken);

            var emailItems = tickets
                .Select(t => new OrderTicketEmailItem(
                    t.TicketCode,
                    t.TicketTypeName,
                    _qrTokens.CreateToken(t.Id)))
                .ToList();

            await _ticketEmailSender.SendOrderConfirmationAsync(
                new OrderTicketEmailNotification(
                    header.OrderCode,
                    header.CustomerEmail,
                    header.CustomerName,
                    header.EventTitle,
                    header.EventStartsAt,
                    header.VenueName,
                    header.City,
                    header.TotalAmount,
                    header.Currency,
                    emailItems),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Không thể gửi email xác nhận đặt vé sau SePay webhook cho OrderId={OrderId}.",
                orderId);
        }
    }

    private static SePayWebhookResult Ok(string message) =>
        new(200, new SePayWebhookResponse(true, message));

    private static SePayWebhookResult Fail(int statusCode, string message) =>
        new(statusCode, new SePayWebhookResponse(false, message));

    [GeneratedRegex("EGO([0-9A-F]{32})")]
    private static partial Regex EgoOrderCodePattern();
}
