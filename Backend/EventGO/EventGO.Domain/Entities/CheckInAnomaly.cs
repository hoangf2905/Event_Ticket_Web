using EventGO.Domain.Enums;

namespace EventGO.Domain.Entities;

/// <summary>
/// Một lượt quét vào cổng bị từ chối vì dấu hiệu bất thường (FR46).
/// Không lưu token QR thô; vé giả thì không có TicketId.
/// </summary>
public class CheckInAnomaly
{
    public Guid Id { get; set; } = Guid.NewGuid();

    // Sự kiện nơi vé bị quét (không phải sự kiện của vé).
    public Guid EventId { get; set; }

    public Guid? TicketId { get; set; }

    public Guid StaffUserId { get; set; }

    public CheckInAnomalyKind Kind { get; set; }

    // Mã lý do, ví dụ ORDER_REFUNDED khi Kind = TicketNotUsable.
    public string? Detail { get; set; }

    public DateTimeOffset OccurredAt { get; set; }
}
