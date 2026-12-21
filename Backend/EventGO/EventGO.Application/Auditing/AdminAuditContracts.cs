using System.ComponentModel.DataAnnotations;

namespace EventGO.Application.Auditing;

/// <summary>Tên thao tác quản trị ghi vào nhật ký (FR70).</summary>
public static class AdminAuditActions
{
    public const string EventApprove = "event.approve";
    public const string EventReject = "event.reject";
    public const string EventHide = "event.hide";
    public const string UserAssignRole = "user.assign-role";
    public const string UserUpdateStatus = "user.update-status";
    public const string UserCreate = "user.create";
    public const string CategoryCreate = "category.create";
    public const string CategoryUpdate = "category.update";
    public const string CategoryUpdateStatus = "category.update-status";
    public const string OrganizerApplicationApprove = "organizer-application.approve";
    public const string OrganizerApplicationReject = "organizer-application.reject";
}

/// <summary>Loại đối tượng bị tác động, ghi vào cột TargetType.</summary>
public static class AdminAuditTargets
{
    public const string Event = "Event";
    public const string User = "User";
    public const string EventCategory = "EventCategory";
    public const string OrganizerApplication = "OrganizerApplication";
}

public interface IAdminAuditLogger
{
    /// <summary>
    /// Thêm một dòng nhật ký vào DbContext hiện tại, không gọi SaveChanges:
    /// dòng này được lưu cùng lúc (cùng transaction) với thao tác gọi nó.
    /// Không bao giờ truyền mật khẩu hay token vào before/after.
    /// </summary>
    void Add(
        Guid actorUserId,
        string action,
        string targetType,
        string targetId,
        object? before,
        object? after,
        string? reason = null);
}

/// <summary>Bộ lọc tra cứu nhật ký quản trị (UC27-3A). Tham số query camelCase.</summary>
public sealed class AdminAuditLogQuery : IValidatableObject
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public Guid? ActorUserId { get; set; }

    [StringLength(100)]
    public string? Action { get; set; }

    [StringLength(50)]
    public string? TargetType { get; set; }

    [StringLength(64)]
    public string? TargetId { get; set; }

    /// <summary>Tra từ một dòng nhật ký sang các dòng log cùng request (header X-Correlation-Id).</summary>
    [StringLength(64)]
    public string? CorrelationId { get; set; }

    public DateTimeOffset? From { get; set; }

    public DateTimeOffset? To { get; set; }

    [Range(1, 100_000)]
    public int Page { get; set; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; set; } = DefaultPageSize;

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (From > To)
        {
            yield return new("Thời điểm bắt đầu phải trước thời điểm kết thúc.", [nameof(From)]);
        }
    }
}

/// <summary>Thao tác của hệ thống: ActorUserId null, ActorName "Hệ thống", ActorEmail rỗng.</summary>
public sealed record AdminAuditLogResponse(
    Guid Id,
    Guid? ActorUserId,
    string ActorEmail,
    string ActorName,
    string Action,
    string TargetType,
    string TargetId,
    string? BeforeJson,
    string? AfterJson,
    string? Reason,
    string? IpAddress,
    string? CorrelationId,
    DateTimeOffset CreatedAt);

public interface IAdminAuditLogQueryService
{
    /// <summary>Mới nhất lên đầu; TotalCount là tổng trước khi phân trang.</summary>
    Task<(List<AdminAuditLogResponse> Items, int TotalCount)> SearchAsync(
        AdminAuditLogQuery query,
        CancellationToken cancellationToken = default);
}
