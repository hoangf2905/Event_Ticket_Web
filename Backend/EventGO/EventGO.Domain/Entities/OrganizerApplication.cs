using EventGO.Domain.Enums;

namespace EventGO.Domain.Entities;

/// <summary>
/// Yêu cầu nâng quyền lên Ban tổ chức (FR10, UC04 luồng 3B). Admin duyệt
/// hoặc từ chối kèm lý do (FR66, UC22 luồng 4C). Mỗi người dùng có tối đa
/// một yêu cầu đang chờ duyệt.
/// </summary>
public class OrganizerApplication
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string OrganizationName { get; set; } = string.Empty;

    public string ContactEmail { get; set; } = string.Empty;

    public string ContactPhone { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public OrganizerApplicationStatus Status { get; set; }
        = OrganizerApplicationStatus.Pending;

    public string? ReviewNote { get; set; }

    public Guid? ReviewedByUserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? ReviewedAt { get; set; }

    public byte[] RowVersion { get; set; } = [];
}
