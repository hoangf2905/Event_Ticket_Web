using System.ComponentModel.DataAnnotations;
using EventGO.Domain.Enums;

namespace EventGO.Application.Orders;

public sealed class CreateOrderRequest
{
    public Guid ReservationId { get; init; }

    [Required(ErrorMessage = "Vui lòng nhập họ và tên.")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "Họ tên phải có từ 2 đến 150 ký tự.")]
    public string CustomerName { get; init; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập email.")]
    [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
    [MaxLength(256)]
    public string CustomerEmail { get; init; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
    [MaxLength(30)]
    [RegularExpression(@"^0\d{9,10}$", ErrorMessage = "Số điện thoại gồm 10–11 chữ số, bắt đầu bằng 0.")]
    public string CustomerPhone { get; init; } = string.Empty;
}

public sealed record OrderItemResponse(
    Guid Id,
    Guid TicketTypeId,
    string TicketTypeName,
    decimal UnitPriceSnapshot,
    int Quantity);

public sealed record OrderResponse(
    Guid Id,
    Guid ReservationId,
    Guid EventId,
    OrderStatus Status,
    decimal TotalAmount,
    string Currency,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<OrderItemResponse> Items);

public sealed record OrderPaymentSummaryResponse(
    Guid Id,
    string Provider,
    string PaymentReference,
    decimal Amount,
    string Currency,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt,
    string? FailureReason);

public sealed record OrderSummaryResponse(
    Guid Id,
    string OrderCode,
    Guid ReservationId,
    Guid EventId,
    string EventTitle,
    string? EventCoverImageUrl,
    DateTimeOffset EventStartsAt,
    string VenueName,
    string City,
    string CustomerName,
    string CustomerEmail,
    string CustomerPhone,
    string Status,
    decimal TotalAmount,
    string Currency,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? PaidAt,
    IReadOnlyList<OrderItemResponse> Items,
    OrderPaymentSummaryResponse? LatestPayment);

public enum OrderError
{
    None,
    ReservationNotFound,
    ReservationNotActive,
    ReservationExpired,
    AlreadyCreated,
    CurrencyMismatch,
    ConcurrencyConflict,
    // Sự kiện không còn ở trạng thái Đã xuất bản (tạm dừng, ẩn, hủy, chờ duyệt lại).
    EventNotSaleable
}

public sealed record OrderResult(OrderError Error, OrderResponse? Order = null);

public interface IOrderService
{
    Task<OrderResult> CreateAsync(
        Guid userId,
        CreateOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<List<OrderSummaryResponse>> GetMineAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<OrderSummaryResponse?> GetByIdAsync(
        Guid userId,
        Guid orderId,
        CancellationToken cancellationToken = default);
}
