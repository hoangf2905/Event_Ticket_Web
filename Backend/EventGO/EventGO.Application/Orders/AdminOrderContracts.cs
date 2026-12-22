using System.ComponentModel.DataAnnotations;
using EventGO.Domain.Enums;

namespace EventGO.Application.Orders;

/// <summary>
/// Bộ lọc tra cứu đơn hàng toàn hệ thống cho Admin (FR61, UC24 bước 2).
/// Tham số query camelCase; chuỗi tìm theo kiểu "chứa", không phân biệt hoa thường.
/// </summary>
public sealed class AdminOrderQuery : IValidatableObject
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    [StringLength(64)]
    public string? OrderCode { get; set; }

    [StringLength(256)]
    public string? Email { get; set; }

    public Guid? EventId { get; set; }

    [StringLength(200)]
    public string? EventTitle { get; set; }

    /// <summary>
    /// Expired gồm cả đơn còn ở trạng thái chờ thanh toán nhưng đã quá hạn;
    /// PendingPayment chỉ gồm đơn chưa quá hạn.
    /// </summary>
    public OrderStatus? Status { get; set; }

    /// <summary>Lọc theo thời điểm tạo đơn.</summary>
    public DateTimeOffset? From { get; set; }

    public DateTimeOffset? To { get; set; }

    [Range(1, 100_000)]
    public int Page { get; set; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; set; } = DefaultPageSize;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (From is { } from && To is { } to && from > to)
        {
            yield return new ValidationResult(
                "Thời điểm bắt đầu phải trước thời điểm kết thúc.",
                [nameof(From), nameof(To)]);
        }

        if (Status is { } status && !Enum.IsDefined(status))
        {
            yield return new ValidationResult("Trạng thái đơn không hợp lệ.", [nameof(Status)]);
        }
    }
}

public sealed record AdminOrderSummaryResponse(
    Guid Id,
    string OrderCode,
    Guid UserId,
    string CustomerName,
    string CustomerEmail,
    Guid EventId,
    string EventTitle,
    string Status,
    decimal TotalAmount,
    string Currency,
    int TicketCount,
    string? LatestPaymentProvider,
    string? LatestPaymentStatus,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? PaidAt);

public sealed record AdminOrderEventResponse(
    Guid Id,
    string Title,
    DateTimeOffset StartsAt,
    string VenueName,
    string City,
    Guid OrganizationId,
    string OrganizationName);

public sealed record AdminOrderPaymentResponse(
    Guid Id,
    string Provider,
    string PaymentReference,
    string? ProviderTransactionId,
    decimal Amount,
    string Currency,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt,
    string? FailureReason);

/// <summary>Không có mã QR: Admin tra cứu không cần, và lộ ra thì vé bị dùng thay.</summary>
public sealed record AdminOrderTicketResponse(
    Guid Id,
    string TicketCode,
    string TicketTypeName,
    string Status,
    DateTimeOffset IssuedAt,
    DateTimeOffset? UsedAt);

/// <summary>FromStatus null là lúc tạo đơn.</summary>
public sealed record AdminOrderStatusChangeResponse(
    string? FromStatus,
    string ToStatus,
    DateTimeOffset ChangedAt);

public sealed record AdminOrderDetailResponse(
    Guid Id,
    string OrderCode,
    Guid UserId,
    string? AccountEmail,
    string CustomerName,
    string CustomerEmail,
    string CustomerPhone,
    string Status,
    decimal TotalAmount,
    string Currency,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? PaidAt,
    AdminOrderEventResponse Event,
    IReadOnlyList<OrderItemResponse> Items,
    IReadOnlyList<AdminOrderPaymentResponse> Payments,
    IReadOnlyList<AdminOrderTicketResponse> Tickets,
    IReadOnlyList<AdminOrderStatusChangeResponse> StatusHistory);

public interface IAdminOrderQueryService
{
    Task<(List<AdminOrderSummaryResponse> Items, int TotalCount)> SearchAsync(
        AdminOrderQuery query,
        CancellationToken cancellationToken = default);

    Task<AdminOrderDetailResponse?> GetAsync(
        Guid orderId,
        CancellationToken cancellationToken = default);
}
