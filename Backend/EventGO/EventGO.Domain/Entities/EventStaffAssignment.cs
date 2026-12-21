namespace EventGO.Domain.Entities;

/// <summary>
/// UC20, FR42: tài khoản Nhân viên check-in được phân công soát vé cho một sự kiện.
/// Gỡ phân công chỉ đặt IsActive = false vì CheckIns tham chiếu tới bản ghi này.
/// </summary>
public class EventStaffAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid EventId { get; set; }

    /// <summary>Tài khoản có vai CheckInStaff (AspNetUsers.Id).</summary>
    public Guid StaffUserId { get; set; }

    public Guid AssignedByUserId { get; set; }

    /// <summary>Ca hoặc cổng phụ trách (UC20 bước 4), không bắt buộc.</summary>
    public string? Note { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset AssignedAt { get; set; }
        = DateTimeOffset.UtcNow;
}
