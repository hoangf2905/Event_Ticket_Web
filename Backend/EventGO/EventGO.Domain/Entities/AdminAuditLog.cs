namespace EventGO.Domain.Entities;

/// <summary>
/// Nhật ký thao tác quản trị (FR70): ai làm gì, với đối tượng nào, lúc nào,
/// giá trị trước/sau. Ghi cùng transaction với thao tác nên không bao giờ
/// có thao tác thành công mà thiếu nhật ký.
/// </summary>
public class AdminAuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Null: thao tác do hệ thống thực hiện (vd. migration nâng vai), không có Admin cụ thể.</summary>
    public Guid? ActorUserId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string TargetType { get; set; } = string.Empty;

    public string TargetId { get; set; } = string.Empty;

    public string? BeforeJson { get; set; }

    public string? AfterJson { get; set; }

    public string? Reason { get; set; }

    public string? IpAddress { get; set; }

    public string? CorrelationId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
