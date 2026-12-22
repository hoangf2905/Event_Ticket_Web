using EventGO.Domain.Enums;

namespace EventGO.Domain.Entities;

/// <summary>
/// Một lần đơn hàng đổi trạng thái (FR61). FromStatus null là lúc tạo đơn.
/// Được ghi tự động khi lưu qua EF Core, không tự tạo trong code nghiệp vụ.
/// </summary>
public class OrderStatusHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid OrderId { get; set; }

    public OrderStatus? FromStatus { get; set; }

    public OrderStatus ToStatus { get; set; }

    public DateTimeOffset ChangedAt { get; set; }
}
