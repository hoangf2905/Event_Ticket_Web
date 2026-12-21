using System.ComponentModel.DataAnnotations;
using EventGO.Application.Tickets.Dtos;

namespace EventGO.Application.Tickets;

public enum TicketCheckInError
{
    None,
    // Không có phân công soát vé còn hiệu lực cho sự kiện (UC21 ngoại lệ 6).
    Forbidden,
    // Ngoài khung giờ check-in (UC21 ngoại lệ 5).
    OutsideWindow,
    // Vé giả hoặc token/mã vé sai (UC21 ngoại lệ 2).
    TicketNotFound,
    // Vé thuộc sự kiện khác (UC21 ngoại lệ 3).
    WrongEvent,
    // Vé đã hủy, đơn hoàn tiền/hủy hoặc sự kiện đã hủy (UC21 ngoại lệ 4); lý do ở Reason.
    TicketNotValid,
    // Vé đã sử dụng (UC21 ngoại lệ 1).
    AlreadyCheckedIn
}

/// <summary>Mã lý do vé không dùng được, trả cho nhân viên ở trường "reason".</summary>
public static class TicketNotUsableReasons
{
    public const string TicketCancelled = "TICKET_CANCELLED";
    public const string OrderRefunded = "ORDER_REFUNDED";
    public const string OrderCancelled = "ORDER_CANCELLED";
    public const string OrderNotPaid = "ORDER_NOT_PAID";
    public const string EventCancelled = "EVENT_CANCELLED";
}

public sealed record CheckInWindow(DateTimeOffset OpensAt, DateTimeOffset ClosesAt);

public sealed record TicketCheckInResult(
    TicketValidationResponse? Ticket,
    TicketCheckInError Error,
    string? Reason = null,
    CheckInWindow? Window = null);

/// <summary>
/// Khung giờ check-in (BR09): mở trước giờ bắt đầu một khoảng cấu hình,
/// đóng lúc sự kiện kết thúc. Cấu hình ở mục "CheckIn".
/// </summary>
public sealed class CheckInOptions
{
    public const string SectionName = "CheckIn";

    public TimeSpan OpensBeforeStart { get; set; } = TimeSpan.FromHours(2);

    public CheckInWindow WindowFor(DateTimeOffset startsAt, DateTimeOffset endsAt) =>
        new(startsAt - OpensBeforeStart, endsAt);
}

/// <summary>Vé cần xác thực: token QR quét được, hoặc mã vé nhập tay (UC21 2A).</summary>
public class ValidateTicketRequest : IValidatableObject
{
    [StringLength(200)]
    public string? QrToken { get; set; }

    [StringLength(30)]
    public string? TicketCode { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var hasQr = !string.IsNullOrWhiteSpace(QrToken);
        var hasCode = !string.IsNullOrWhiteSpace(TicketCode);
        if (hasQr == hasCode)
        {
            yield return new ValidationResult(
                "Gửi đúng một trong hai: mã QR hoặc mã vé.",
                [nameof(QrToken), nameof(TicketCode)]);
        }
    }
}

public class CheckInTicketRequest : ValidateTicketRequest
{
    [StringLength(100)]
    public string? GateName { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }
}

/// <summary>FR47: số vé đã check-in so với số vé đã bán của sự kiện.</summary>
public sealed record CheckInStatsResponse(Guid EventId, int CheckedIn, int Sold);
