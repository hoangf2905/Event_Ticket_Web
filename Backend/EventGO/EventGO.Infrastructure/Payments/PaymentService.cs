using EventGO.Application.Payments;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using EventGO.Infrastructure.Tickets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Payments;

public sealed class PaymentService : IPaymentService
{
    private sealed record CachedCheckoutInfo(
        string BankId,
        string AccountName,
        string AccountNumber,
        string QrUrl);

    private readonly EventGoDbContext _dbContext;
    private readonly IPaymentGatewayClient _gatewayClient;
    private readonly IPaymentCompletionService _completionService;
    private readonly ITicketEmailSender _ticketEmailSender;
    private readonly TicketQrTokens _qrTokens;
    private readonly IMemoryCache _memoryCache;
    private readonly TimeProvider _timeProvider;
    private readonly PaymentGateOptions _options;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(
        EventGoDbContext dbContext,
        IPaymentGatewayClient gatewayClient,
        IPaymentCompletionService completionService,
        ITicketEmailSender ticketEmailSender,
        TicketQrTokens qrTokens,
        IMemoryCache memoryCache,
        TimeProvider timeProvider,
        IOptions<PaymentGateOptions> options,
        ILogger<PaymentService> logger)
    {
        _dbContext = dbContext;
        _gatewayClient = gatewayClient;
        _completionService = completionService;
        _ticketEmailSender = ticketEmailSender;
        _qrTokens = qrTokens;
        _memoryCache = memoryCache;
        _timeProvider = timeProvider;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<PaymentOperationResult<CreatePaymentResponse>> CreatePaymentAsync(
        Guid userId,
        CreatePaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.OrderId == Guid.Empty)
        {
            return new(PaymentOperationError.InvalidRequest, Message: "OrderId không hợp lệ.");
        }

        var order = await _dbContext.Orders
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Id == request.OrderId && x.UserId == userId,
                cancellationToken);

        if (order is null)
        {
            return new(PaymentOperationError.OrderNotFound, Message: "Không tìm thấy đơn hàng.");
        }

        if (order.Status == OrderStatus.Paid)
        {
            var paidPayment = await _dbContext.Payments
                .AsNoTracking()
                .Where(x => x.OrderId == order.Id && x.Status == PaymentStatus.Succeeded)
                .OrderByDescending(x => x.PaidAt)
                .FirstOrDefaultAsync(cancellationToken);

            return new(
                PaymentOperationError.None,
                new CreatePaymentResponse(
                    paidPayment?.Id ?? Guid.Empty,
                    order.Id,
                    order.OrderCode,
                    paidPayment?.PaymentReference ?? string.Empty,
                    "SUCCESS",
                    string.Empty,
                    _options.FallbackBankId,
                    _options.FallbackAccountName,
                    _options.FallbackAccountNumber,
                    order.TotalAmount,
                    order.Currency,
                    order.ExpiresAt));
        }

        if (order.Status != OrderStatus.PendingPayment)
        {
            return new(
                PaymentOperationError.OrderNotPayable,
                Message: "Đơn hàng không ở trạng thái chờ thanh toán.");
        }

        var now = _timeProvider.GetUtcNow();
        if (order.ExpiresAt <= now)
        {
            return new(
                PaymentOperationError.OrderExpired,
                Message: "Đơn hàng đã hết thời hạn thanh toán.");
        }

        // BR01, FR19: sự kiện tạm dừng/ẩn/hủy hoặc đang chờ duyệt lại thì ngừng bán,
        // không mở (hay trả lại) giao dịch thanh toán. Callback của giao dịch đã mở
        // trước đó vẫn được xử lý (UC08 luồng 4A) vì tiền có thể đã chuyển.
        var eventStatus = await _dbContext.Events
            .AsNoTracking()
            .Where(x => x.Id == order.EventId)
            .Select(x => x.Status)
            .SingleAsync(cancellationToken);
        if (eventStatus != EventStatus.Published)
        {
            return new(
                PaymentOperationError.EventNotSaleable,
                Message: "Sự kiện đang tạm dừng bán vé hoặc không còn mở bán, không thể thanh toán.");
        }

        // Vé miễn phí (0đ): hoàn tất ngay thông qua PaymentCompletionService mà không cần gọi PaymentGate QR.
        if (order.TotalAmount <= 0)
        {
            var freePayment = await _dbContext.Payments
                .SingleOrDefaultAsync(
                    x => x.OrderId == order.Id && x.Status == PaymentStatus.Pending,
                    cancellationToken);

            if (freePayment is null)
            {
                freePayment = new Payment
                {
                    OrderId = order.Id,
                    Provider = _options.ProviderName,
                    PaymentReference = $"FREE-{order.OrderCode}",
                    Amount = 0,
                    Currency = order.Currency,
                    Status = PaymentStatus.Pending,
                    CreatedAt = now
                };
                _dbContext.Payments.Add(freePayment);
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            var completion = await _completionService.CompleteVerifiedPaymentAsync(
                freePayment.Id,
                freePayment.PaymentReference,
                cancellationToken);

            if (completion.Error != PaymentCompletionError.None)
            {
                return new(
                    PaymentOperationError.Conflict,
                    Message: "Không thể phát hành vé miễn phí. Vui lòng thử lại.");
            }

            if (!completion.AlreadyCompleted)
            {
                await TrySendOrderConfirmationEmailAsync(order.Id, cancellationToken);
            }

            return new(
                PaymentOperationError.None,
                new CreatePaymentResponse(
                    freePayment.Id,
                    order.Id,
                    order.OrderCode,
                    freePayment.PaymentReference,
                    "SUCCESS",
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    0,
                    order.Currency,
                    order.ExpiresAt));
        }

        var existingPending = await _dbContext.Payments
            .SingleOrDefaultAsync(
                x => x.OrderId == order.Id
                    && x.Provider == _options.ProviderName
                    && x.Status == PaymentStatus.Pending,
                cancellationToken);

        if (existingPending is not null
            && _memoryCache.TryGetValue<CachedCheckoutInfo>(
                CacheKey(existingPending.PaymentReference),
                out var cached)
            && cached is not null)
        {
            return new(
                PaymentOperationError.None,
                new CreatePaymentResponse(
                    existingPending.Id,
                    order.Id,
                    order.OrderCode,
                    existingPending.PaymentReference,
                    "PENDING",
                    cached.QrUrl,
                    cached.BankId,
                    cached.AccountName,
                    cached.AccountNumber,
                    existingPending.Amount,
                    existingPending.Currency,
                    order.ExpiresAt));
        }

        var roundedAmount = Convert.ToInt64(decimal.Round(order.TotalAmount, 0, MidpointRounding.AwayFromZero));
        var timestamp = now.ToUnixTimeSeconds();
        var signature = PaymentGateSignatures.SignCreatePayment(
            order.OrderCode,
            roundedAmount,
            timestamp,
            _options.Secret);

        PaymentGateBuildResult buildResult;
        try
        {
            buildResult = await _gatewayClient.CreateBuildPaymentAsync(
                order.OrderCode,
                roundedAmount,
                timestamp,
                signature,
                cancellationToken);
        }
        catch (PaymentGatewayException ex)
        {
            _logger.LogError(ex, "Lỗi gọi PaymentGate createbuildpayment cho đơn {OrderCode}.", order.OrderCode);
            return new(
                ex.IsUnavailable
                    ? PaymentOperationError.GatewayUnavailable
                    : PaymentOperationError.GatewayRejected,
                Message: ex.Message);
        }

        var qrUrl = BuildVietQrUrl(
            buildResult.BankId,
            buildResult.AccountNumber,
            buildResult.AccountName,
            roundedAmount,
            order.OrderCode);

        Payment payment;
        if (existingPending is not null)
        {
            existingPending.PaymentReference = buildResult.BuildId;
            existingPending.CreatedAt = now;
            payment = existingPending;
        }
        else
        {
            payment = new Payment
            {
                OrderId = order.Id,
                Provider = _options.ProviderName,
                PaymentReference = buildResult.BuildId,
                Amount = order.TotalAmount,
                Currency = order.Currency,
                Status = PaymentStatus.Pending,
                CreatedAt = now
            };
            _dbContext.Payments.Add(payment);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _memoryCache.Set(
            CacheKey(buildResult.BuildId),
            new CachedCheckoutInfo(
                buildResult.BankId,
                buildResult.AccountName,
                buildResult.AccountNumber,
                qrUrl),
            TimeSpan.FromMinutes(30));

        _logger.LogInformation(
            "Tạo giao dịch PaymentGate thành công: Order={OrderCode}, BuildId={BuildId}",
            order.OrderCode,
            buildResult.BuildId);

        return new(
            PaymentOperationError.None,
            new CreatePaymentResponse(
                payment.Id,
                order.Id,
                order.OrderCode,
                buildResult.BuildId,
                "PENDING",
                qrUrl,
                buildResult.BankId,
                buildResult.AccountName,
                buildResult.AccountNumber,
                payment.Amount,
                payment.Currency,
                order.ExpiresAt));
    }

    public async Task<PaymentOperationResult<NotifyPaidResponse>> NotifyPaidAsync(
        Guid userId,
        NotifyPaidRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = await FindUserOrderAsync(userId, request.OrderId, request.BookingId, cancellationToken);
        if (order is null)
        {
            return new(PaymentOperationError.OrderNotFound, Message: "Không tìm thấy đơn hàng.");
        }

        var payment = await _dbContext.Payments
            .AsNoTracking()
            .Where(x => x.OrderId == order.Id)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (payment is null)
        {
            return new(
                PaymentOperationError.PaymentNotFound,
                Message: $"Không tìm thấy giao dịch thanh toán cho đơn {order.OrderCode}.");
        }

        if (payment.Status == PaymentStatus.Succeeded || order.Status == OrderStatus.Paid)
        {
            return new(
                PaymentOperationError.None,
                new NotifyPaidResponse("Giao dịch đã xác nhận.", order.Id, order.OrderCode, "SUCCESS"));
        }

        if (payment.Status != PaymentStatus.Pending || order.Status != OrderStatus.PendingPayment)
        {
            return new(
                PaymentOperationError.PaymentNotPending,
                Message: "Giao dịch không còn ở trạng thái chờ xác nhận.");
        }

        if (order.ExpiresAt <= _timeProvider.GetUtcNow())
        {
            return new(
                PaymentOperationError.OrderExpired,
                Message: "Đơn hàng đã hết thời hạn thanh toán.");
        }

        try
        {
            await _gatewayClient.TriggerCallbackAsync(payment.PaymentReference, cancellationToken);
        }
        catch (PaymentGatewayException ex)
        {
            _logger.LogError(ex, "Lỗi kích hoạt callback PaymentGate cho BuildId={BuildId}", payment.PaymentReference);
            return new(
                ex.IsUnavailable
                    ? PaymentOperationError.GatewayUnavailable
                    : PaymentOperationError.GatewayRejected,
                Message: ex.Message);
        }

        var updatedStatus = await _dbContext.Payments
            .AsNoTracking()
            .Where(x => x.Id == payment.Id)
            .Select(x => x.Status)
            .SingleAsync(cancellationToken);

        return new(
            PaymentOperationError.None,
            new NotifyPaidResponse(
                "Đã kích hoạt xác nhận thanh toán.",
                order.Id,
                order.OrderCode,
                updatedStatus == PaymentStatus.Succeeded ? "SUCCESS" : "PENDING"));
    }

    public async Task<PaymentOperationResult<PaymentStatusResponse>> GetStatusAsync(
        Guid userId,
        string orderOrBookingId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(orderOrBookingId))
        {
            return new(PaymentOperationError.InvalidRequest, Message: "Mã đơn hàng không hợp lệ.");
        }

        var trimmed = orderOrBookingId.Trim();
        var parsedGuid = Guid.TryParse(trimmed, out var orderId) ? orderId : (Guid?)null;
        var order = await FindUserOrderAsync(userId, parsedGuid, trimmed, cancellationToken);

        if (order is null)
        {
            return new(
                PaymentOperationError.OrderNotFound,
                new PaymentStatusResponse(Guid.Empty, trimmed, "NOT_FOUND"),
                "Không tìm thấy đơn hàng.");
        }

        var payment = await _dbContext.Payments
            .AsNoTracking()
            .Where(x => x.OrderId == order.Id)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (order.Status == OrderStatus.Paid || payment?.Status == PaymentStatus.Succeeded)
        {
            return new(
                PaymentOperationError.None,
                new PaymentStatusResponse(
                    order.Id,
                    order.OrderCode,
                    "SUCCESS",
                    payment?.PaidAt ?? order.PaidAt));
        }

        if (payment is null)
        {
            var noPaymentStatus = order.ExpiresAt <= _timeProvider.GetUtcNow()
                ? "EXPIRED"
                : "NOT_FOUND";
            return new(
                PaymentOperationError.None,
                new PaymentStatusResponse(order.Id, order.OrderCode, noPaymentStatus));
        }

        var statusText = payment.Status switch
        {
            PaymentStatus.Pending when order.ExpiresAt <= _timeProvider.GetUtcNow() => "EXPIRED",
            PaymentStatus.Pending => "PENDING",
            PaymentStatus.Failed => "FAILED",
            PaymentStatus.Cancelled => "CANCELLED",
            PaymentStatus.Refunded => "REFUNDED",
            _ => "PENDING"
        };

        return new(
            PaymentOperationError.None,
            new PaymentStatusResponse(order.Id, order.OrderCode, statusText, payment.PaidAt));
    }

    public async Task<PaymentOperationResult<PaymentStatusResponse>> HandleWebhookAsync(
        PaymentGateWebhookRequest payload,
        string? signatureHeader,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(payload.BuildId)
            || string.IsNullOrWhiteSpace(payload.BookingId)
            || string.IsNullOrWhiteSpace(payload.Status))
        {
            return new(PaymentOperationError.InvalidRequest, Message: "Payload webhook không hợp lệ.");
        }

        var nowSeconds = _timeProvider.GetUtcNow().ToUnixTimeSeconds();
        if (Math.Abs(nowSeconds - payload.Timestamp) > _options.TimestampToleranceSeconds)
        {
            _logger.LogWarning("Webhook timestamp hết hạn cho BuildId={BuildId}", payload.BuildId);
            return new(PaymentOperationError.InvalidSignature, Message: "Timestamp webhook đã hết hạn.");
        }

        var roundedAmount = Convert.ToInt64(decimal.Round(payload.Amount, 0, MidpointRounding.AwayFromZero));
        if (!PaymentGateSignatures.VerifyWebhook(
            payload.BuildId,
            payload.BookingId,
            roundedAmount,
            payload.Status,
            payload.Timestamp,
            signatureHeader,
            _options.Secret))
        {
            _logger.LogWarning(
                "Chữ ký Webhook không hợp lệ cho BuildId={BuildId}, BookingId={BookingId}",
                payload.BuildId,
                payload.BookingId);
            return new(PaymentOperationError.InvalidSignature, Message: "Chữ ký Webhook không hợp lệ.");
        }

        var row = await (
            from payment in _dbContext.Payments
            join order in _dbContext.Orders on payment.OrderId equals order.Id
            where payment.PaymentReference == payload.BuildId
                && (order.OrderCode == payload.BookingId
                    || order.Id.ToString() == payload.BookingId)
            select new { Payment = payment, Order = order }
        ).SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            _logger.LogWarning(
                "Webhook nhận giao dịch không tồn tại: BuildId={BuildId}, BookingId={BookingId}",
                payload.BuildId,
                payload.BookingId);
            return new(
                PaymentOperationError.None,
                new PaymentStatusResponse(Guid.Empty, payload.BookingId, "NOT_FOUND"),
                "Giao dịch không tồn tại, bỏ qua.");
        }

        var expectedAmount = Convert.ToInt64(decimal.Round(row.Payment.Amount, 0, MidpointRounding.AwayFromZero));
        if (expectedAmount != roundedAmount)
        {
            return new(
                PaymentOperationError.InvalidRequest,
                Message: "Số tiền webhook không khớp với giao dịch.");
        }

        if (string.Equals(payload.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase))
        {
            var completion = await _completionService.CompleteVerifiedPaymentAsync(
                row.Payment.Id,
                payload.BuildId,
                cancellationToken);

            if (completion.Error == PaymentCompletionError.None)
            {
                if (!completion.AlreadyCompleted)
                {
                    await TrySendOrderConfirmationEmailAsync(row.Order.Id, cancellationToken);
                }

                _logger.LogInformation(
                    "Webhook hoàn tất thanh toán và phát hành vé cho Order={OrderCode}",
                    row.Order.OrderCode);
                return new(
                    PaymentOperationError.None,
                    new PaymentStatusResponse(
                        row.Order.Id,
                        row.Order.OrderCode,
                        "SUCCESS",
                        _timeProvider.GetUtcNow()),
                    "Webhook xử lý thành công.");
            }

            if (completion.Error is PaymentCompletionError.LatePaymentPolicyUndefined
                or PaymentCompletionError.ReservationNotActive)
            {
                return new(
                    PaymentOperationError.OrderExpired,
                    Message: "Đơn hàng hoặc phiên giữ vé đã hết hạn.");
            }

            return new(
                PaymentOperationError.Conflict,
                Message: $"Không thể hoàn tất thanh toán ({completion.Error}).");
        }

        if (row.Payment.Status == PaymentStatus.Pending)
        {
            row.Payment.Status = PaymentStatus.Failed;
            row.Payment.FailureReason = $"PaymentGate status: {payload.Status}";
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return new(
            PaymentOperationError.None,
            new PaymentStatusResponse(row.Order.Id, row.Order.OrderCode, "FAILED"),
            "Đã ghi nhận trạng thái thất bại.");
    }

    private Task<Order?> FindUserOrderAsync(
        Guid userId,
        Guid? orderId,
        string? bookingId,
        CancellationToken cancellationToken)
    {
        if (orderId is { } id && id != Guid.Empty)
        {
            return _dbContext.Orders
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(bookingId))
        {
            var code = bookingId.Trim();
            return _dbContext.Orders
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.OrderCode == code && x.UserId == userId, cancellationToken);
        }

        return Task.FromResult<Order?>(null);
    }

    private string BuildVietQrUrl(
        string bankId,
        string accountNumber,
        string accountName,
        long amount,
        string bookingId)
    {
        var addInfo = Uri.EscapeDataString($"Thanh toán {bookingId}");
        var acctEncoded = Uri.EscapeDataString(accountName);
        return $"{_options.VietQrBaseUrl.TrimEnd('/')}/{bankId}-{accountNumber}-qr_only.png"
            + $"?amount={amount}&addInfo={addInfo}&accountName={acctEncoded}";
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
                "Không thể gửi email xác nhận đặt vé cho OrderId={OrderId}.",
                orderId);
        }
    }

    private static string CacheKey(string buildId) => $"paymentgate:build:{buildId}";
}
