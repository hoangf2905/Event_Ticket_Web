using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace EventGO.Application.Payments;

public sealed class CreatePaymentRequest
{
    [Required]
    public Guid OrderId { get; init; }

    [MaxLength(30)]
    public string? PaymentMethod { get; init; }
}

public sealed record CreatePaymentResponse(
    Guid PaymentId,
    Guid OrderId,
    string BookingId,
    string BuildId,
    string Status,
    string QrUrl,
    string BankId,
    string AccountName,
    string AccountNumber,
    decimal Amount,
    string Currency,
    DateTimeOffset ExpiresAt);

public sealed class NotifyPaidRequest
{
    public Guid? OrderId { get; init; }

    [MaxLength(100)]
    public string? BookingId { get; init; }
}

public sealed record NotifyPaidResponse(
    string Message,
    Guid OrderId,
    string BookingId,
    string Status);

public sealed class PaymentGateWebhookRequest
{
    [JsonPropertyName("build_id")]
    public string BuildId { get; set; } = string.Empty;

    [JsonPropertyName("booking_id")]
    public string BookingId { get; set; } = string.Empty;

    [JsonPropertyName("amount")]
    public decimal Amount { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("timestamp")]
    public long Timestamp { get; set; }
}

public sealed record PaymentStatusResponse(
    Guid OrderId,
    string BookingId,
    string Status,
    DateTimeOffset? PaidAt = null);

public sealed record PaymentGateBuildResult(
    string BuildId,
    string BankId,
    string AccountName,
    string AccountNumber,
    string Message);

public sealed class PaymentGatewayException : Exception
{
    public PaymentGatewayException(string message, bool isUnavailable, int? statusCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        IsUnavailable = isUnavailable;
        StatusCode = statusCode;
    }

    public bool IsUnavailable { get; }

    public int? StatusCode { get; }
}

public enum PaymentOperationError
{
    None,
    InvalidRequest,
    OrderNotFound,
    OrderNotPayable,
    OrderExpired,
    PaymentNotFound,
    PaymentNotPending,
    GatewayUnavailable,
    GatewayRejected,
    InvalidSignature,
    Conflict,
    // Sự kiện không còn ở trạng thái Đã xuất bản: không mở giao dịch thanh toán mới.
    EventNotSaleable
}

public sealed record PaymentOperationResult<T>(
    PaymentOperationError Error,
    T? Data = default,
    string? Message = null);

public interface IPaymentGatewayClient
{
    Task<PaymentGateBuildResult> CreateBuildPaymentAsync(
        string bookingId,
        long amount,
        long timestamp,
        string signature,
        CancellationToken cancellationToken = default);

    Task TriggerCallbackAsync(
        string buildId,
        CancellationToken cancellationToken = default);
}

public interface IPaymentService
{
    Task<PaymentOperationResult<CreatePaymentResponse>> CreatePaymentAsync(
        Guid userId,
        CreatePaymentRequest request,
        CancellationToken cancellationToken = default);

    Task<PaymentOperationResult<NotifyPaidResponse>> NotifyPaidAsync(
        Guid userId,
        NotifyPaidRequest request,
        CancellationToken cancellationToken = default);

    Task<PaymentOperationResult<PaymentStatusResponse>> GetStatusAsync(
        Guid userId,
        string orderOrBookingId,
        CancellationToken cancellationToken = default);

    Task<PaymentOperationResult<PaymentStatusResponse>> HandleWebhookAsync(
        PaymentGateWebhookRequest payload,
        string? signatureHeader,
        CancellationToken cancellationToken = default);
}
