using System.ComponentModel.DataAnnotations;

namespace EventGO.Application.Events;

public enum EventStaffError
{
    None,
    // Sự kiện không tồn tại hoặc user không thuộc tổ chức sở hữu sự kiện.
    NotFound,
    Forbidden,
    // UC20 ngoại lệ 1: email không phải tài khoản Nhân viên check-in đang hoạt động.
    StaffNotFound,
    // UC20 ngoại lệ 2: nhân viên đang được phân công cho sự kiện này.
    AlreadyAssigned,
    // UC20 tiền điều kiện và ngoại lệ 3: sự kiện chưa được duyệt, đã kết thúc hoặc đã hủy.
    EventNotAssignable,
    AssignmentNotFound
}

public sealed record EventStaffResult<T>(T? Data, EventStaffError Error)
    where T : class;

/// <summary>UC20 bước 3–4: tìm nhân viên theo email, (tùy chọn) ghi ca hoặc cổng.</summary>
public class AssignEventStaffRequest
{
    [Required(ErrorMessage = "Vui lòng nhập email nhân viên.")]
    [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
    [StringLength(256)]
    public string StaffEmail { get; set; } = string.Empty;

    /// <summary>Ca hoặc cổng phụ trách, không bắt buộc.</summary>
    [StringLength(100)]
    public string? Note { get; set; }
}

public class EventStaffAssignmentResponse
{
    public Guid Id { get; set; }

    public Guid EventId { get; set; }

    public Guid StaffUserId { get; set; }

    public string FullName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? Note { get; set; }

    public bool IsActive { get; set; }

    public DateTimeOffset AssignedAt { get; set; }
}

/// <summary>Sự kiện nhân viên đang được phân công soát vé (GET /api/check-in/my-events).</summary>
public class CheckInEventResponse
{
    public Guid EventId { get; set; }

    public string Title { get; set; } = string.Empty;

    public DateTimeOffset StartsAt { get; set; }

    public DateTimeOffset EndsAt { get; set; }

    public string VenueName { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public string? Note { get; set; }

    // Khung giờ quét được vé (BR09, UC21 ngoại lệ 5).
    public DateTimeOffset CheckInOpensAt { get; set; }

    public DateTimeOffset CheckInClosesAt { get; set; }
}

/// <summary>UC20 bước 3: tài khoản Nhân viên check-in tìm thấy theo email, để BTC chọn.</summary>
public sealed record StaffLookupResponse(Guid UserId, string FullName, string Email, bool AlreadyAssigned);

public interface IEventStaffService
{
    /// <summary>
    /// UC20 bước 3: tìm tài khoản Nhân viên check-in đang hoạt động theo email.
    /// Không thay đổi gì; StaffNotFound khi email không thuộc tài khoản nào như vậy (ngoại lệ 1).
    /// </summary>
    Task<EventStaffResult<StaffLookupResponse>> LookupStaffAsync(
        Guid eventId,
        Guid currentUserId,
        bool isPlatformAdmin,
        string email,
        CancellationToken cancellationToken = default);

    /// <param name="isPlatformAdmin">UC20: Admin được phân công cho mọi sự kiện.</param>
    Task<EventStaffResult<List<EventStaffAssignmentResponse>>> GetAsync(
        Guid eventId,
        Guid currentUserId,
        bool isPlatformAdmin,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// UC20: gán một tài khoản Nhân viên check-in cho sự kiện theo email và gửi thông báo.
    /// Phân công đã bị gỡ trước đó sẽ được kích hoạt lại.
    /// </summary>
    Task<EventStaffResult<EventStaffAssignmentResponse>> AssignAsync(
        Guid eventId,
        Guid currentUserId,
        bool isPlatformAdmin,
        AssignEventStaffRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>UC20 luồng 3A: gỡ phân công, nhân viên mất quyền quét vé ngay.</summary>
    Task<EventStaffResult<EventStaffAssignmentResponse>> RevokeAsync(
        Guid eventId,
        Guid currentUserId,
        bool isPlatformAdmin,
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sự kiện đang phân công cho nhân viên: đã duyệt (Published, Paused), chưa kết thúc,
    /// sắp theo giờ bắt đầu.
    /// </summary>
    Task<List<CheckInEventResponse>> GetMyCheckInEventsAsync(
        Guid staffUserId,
        CancellationToken cancellationToken = default);
}

/// <summary>UC20 bước 5: thông tin gửi cho nhân viên vừa được phân công.</summary>
public sealed record EventStaffAssignedNotification(
    string StaffEmail,
    string StaffName,
    string EventTitle,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string VenueName,
    string Address,
    string? Note);

public interface IEventStaffNotifier
{
    /// <summary>Gọi sau khi phân công đã lưu. Lỗi gửi không làm hỏng thao tác phân công.</summary>
    Task NotifyAssignedAsync(
        EventStaffAssignedNotification notification,
        CancellationToken cancellationToken = default);
}
