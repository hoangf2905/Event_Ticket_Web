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
