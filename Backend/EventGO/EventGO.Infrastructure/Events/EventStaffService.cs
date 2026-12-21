using EventGO.Application.Authentication;
using EventGO.Application.Authorization;
using EventGO.Application.Events;
using EventGO.Application.Tickets;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Events;

/// <summary>
/// UC20, FR42: phân công tài khoản Nhân viên check-in cho từng sự kiện.
/// </summary>
public sealed class EventStaffService : IEventStaffService
{
    private readonly EventGoDbContext _dbContext;
    private readonly IOrganizationAuthorizer _authorizer;
    private readonly IEventStaffNotifier _notifier;
    private readonly TimeProvider _timeProvider;
    private readonly CheckInOptions _checkInOptions;

    public EventStaffService(
        EventGoDbContext dbContext,
        IOrganizationAuthorizer authorizer,
        IEventStaffNotifier notifier,
        TimeProvider timeProvider,
        IOptions<CheckInOptions> checkInOptions)
    {
        _checkInOptions = checkInOptions.Value;
        _dbContext = dbContext;
        _authorizer = authorizer;
        _notifier = notifier;
        _timeProvider = timeProvider;
    }

    public async Task<EventStaffResult<List<EventStaffAssignmentResponse>>> GetAsync(
        Guid eventId,
        Guid currentUserId,
        bool isPlatformAdmin,
        CancellationToken cancellationToken = default)
    {
        var error = await AuthorizeAsync(eventId, currentUserId, isPlatformAdmin, cancellationToken);
        if (error != EventStaffError.None)
        {
            return new(null, error);
        }

        var assignments = await AssignmentQuery()
            .Where(x => x.EventId == eventId)
            .OrderBy(x => x.AssignedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);

        return new(assignments, EventStaffError.None);
    }

    public async Task<EventStaffResult<EventStaffAssignmentResponse>> AssignAsync(
        Guid eventId,
        Guid currentUserId,
        bool isPlatformAdmin,
        AssignEventStaffRequest request,
        CancellationToken cancellationToken = default)
    {
        var error = await AuthorizeAsync(eventId, currentUserId, isPlatformAdmin, cancellationToken);
        if (error != EventStaffError.None)
        {
            return new(null, error);
        }

        var evt = await _dbContext.Events
            .AsNoTracking()
            .SingleAsync(x => x.Id == eventId, cancellationToken);
        if (!IsAssignable(evt))
        {
            return new(null, EventStaffError.EventNotAssignable);
        }

        // UC20 ngoại lệ 1: chỉ tài khoản Nhân viên check-in đang hoạt động.
        var staff = await FindActiveStaffAsync(request.StaffEmail, cancellationToken);

        if (staff is null)
        {
            return new(null, EventStaffError.StaffNotFound);
        }

        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        var now = _timeProvider.GetUtcNow();

        // Unique index (EventId, StaffUserId): gán lại người đã bị gỡ thì
        // kích hoạt lại bản ghi cũ (CheckIns vẫn tham chiếu bản ghi đó).
        var assignment = await _dbContext.EventStaffAssignments
            .SingleOrDefaultAsync(
                x => x.EventId == eventId && x.StaffUserId == staff.Id,
                cancellationToken);

        if (assignment is { IsActive: true })
        {
            // UC20 ngoại lệ 2: báo trùng và không thêm.
            return new(null, EventStaffError.AlreadyAssigned);
        }

        if (assignment is null)
        {
            assignment = new EventStaffAssignment
            {
                EventId = eventId,
                StaffUserId = staff.Id,
                AssignedByUserId = currentUserId,
                AssignedAt = now,
                Note = note
            };
            _dbContext.EventStaffAssignments.Add(assignment);
        }
        else
        {
            assignment.IsActive = true;
            assignment.AssignedByUserId = currentUserId;
            assignment.AssignedAt = now;
            assignment.Note = note;
        }

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception is DbUpdateConcurrencyException || exception.IsUniqueViolation())
        {
            // Hai yêu cầu phân công cùng một nhân viên cùng lúc: request kia đã lưu.
            _dbContext.ChangeTracker.Clear();
            return new(null, EventStaffError.AlreadyAssigned);
        }

        // UC20 bước 5: thông báo sau khi đã lưu; lỗi gửi không hủy phân công.
        await _notifier.NotifyAssignedAsync(
            new EventStaffAssignedNotification(
                staff.Email ?? string.Empty,
                staff.FullName,
                evt.Title,
                evt.StartsAt,
                evt.EndsAt,
                evt.VenueName,
                evt.Address,
                note),
            CancellationToken.None);

        return new(await MapAsync(assignment.Id, cancellationToken), EventStaffError.None);
    }

    public async Task<EventStaffResult<EventStaffAssignmentResponse>> RevokeAsync(
        Guid eventId,
        Guid currentUserId,
        bool isPlatformAdmin,
        Guid assignmentId,
        CancellationToken cancellationToken = default)
    {
        var error = await AuthorizeAsync(eventId, currentUserId, isPlatformAdmin, cancellationToken);
        if (error != EventStaffError.None)
        {
            return new(null, error);
        }

        var assignment = await _dbContext.EventStaffAssignments
            .SingleOrDefaultAsync(
                x => x.Id == assignmentId && x.EventId == eventId,
                cancellationToken);

        if (assignment is null)
        {
            return new(null, EventStaffError.AssignmentNotFound);
        }

        // UC20 ngoại lệ 3: sự kiện đã kết thúc hoặc đã hủy thì giữ nguyên phân công
        // (là dữ liệu ai đã soát vé).
        var evt = await _dbContext.Events
            .AsNoTracking()
            .SingleAsync(x => x.Id == eventId, cancellationToken);
        if (IsClosed(evt))
        {
            return new(null, EventStaffError.EventNotAssignable);
        }

        // Chỉ gỡ (IsActive = false), không xóa: CheckIns tham chiếu
        // tới phân công để biết ai đã soát vé.
        assignment.IsActive = false;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new(await MapAsync(assignment.Id, cancellationToken), EventStaffError.None);
    }

    public async Task<List<CheckInEventResponse>> GetMyCheckInEventsAsync(
        Guid staffUserId,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();

        var rows = await (
            from assignment in _dbContext.EventStaffAssignments.AsNoTracking()
            join evt in _dbContext.Events.AsNoTracking()
                on assignment.EventId equals evt.Id
            join organization in _dbContext.Organizations.AsNoTracking()
                on evt.OrganizationId equals organization.Id
            where assignment.StaffUserId == staffUserId
                && assignment.IsActive
                && organization.IsActive
                && evt.PublishedAt != null
                && evt.Status != EventStatus.Cancelled
                && evt.Status != EventStatus.Completed
            select new CheckInEventResponse
            {
                EventId = evt.Id,
                Title = evt.Title,
                StartsAt = evt.StartsAt,
                EndsAt = evt.EndsAt,
                VenueName = evt.VenueName,
                Address = evt.Address,
                Status = evt.Status.ToString(),
                Note = assignment.Note
            }
        ).ToListAsync(cancellationToken);

        // Lọc và sắp theo thời gian trong bộ nhớ: SQLite (test) không so sánh
        // được DateTimeOffset; danh sách phân công của một nhân viên nhỏ.
        var events = rows
            .Where(x => x.EndsAt > now)
            .OrderBy(x => x.StartsAt)
            .ThenBy(x => x.EventId)
            .ToList();
        foreach (var item in events)
        {
            var window = _checkInOptions.WindowFor(item.StartsAt, item.EndsAt);
            item.CheckInOpensAt = window.OpensAt;
            item.CheckInClosesAt = window.ClosesAt;
        }

        return events;
    }

    /// <summary>
    /// UC20 tiền điều kiện: sự kiện đã được Admin duyệt (đã từng xuất bản, kể cả khi
    /// đang tạm dừng, bị ẩn hay chờ duyệt lại sau khi sửa) và chưa kết thúc, chưa hủy.
    /// </summary>
    private bool IsAssignable(Event evt) => evt.PublishedAt is not null && !IsClosed(evt);

    /// <summary>UC20 ngoại lệ 3: đã kết thúc hoặc đã hủy.</summary>
    private bool IsClosed(Event evt) =>
        evt.Status is EventStatus.Cancelled or EventStatus.Completed
        || evt.EndsAt <= _timeProvider.GetUtcNow();

    public async Task<EventStaffResult<StaffLookupResponse>> LookupStaffAsync(
        Guid eventId,
        Guid currentUserId,
        bool isPlatformAdmin,
        string email,
        CancellationToken cancellationToken = default)
    {
        var error = await AuthorizeAsync(eventId, currentUserId, isPlatformAdmin, cancellationToken);
        if (error != EventStaffError.None)
        {
            return new(null, error);
        }

        var staff = await FindActiveStaffAsync(email, cancellationToken);
        if (staff is null)
        {
            return new(null, EventStaffError.StaffNotFound);
        }

        // UC20 ngoại lệ 2: cho BTC biết trước người này đã được phân công.
        var alreadyAssigned = await _dbContext.EventStaffAssignments.AnyAsync(
            x => x.EventId == eventId && x.StaffUserId == staff.Id && x.IsActive,
            cancellationToken);

        return new(
            new StaffLookupResponse(staff.Id, staff.FullName, staff.Email ?? string.Empty, alreadyAssigned),
            EventStaffError.None);
    }

    private sealed record StaffAccount(Guid Id, string? Email, string FullName);

    /// <summary>
    /// Tài khoản đang hoạt động, có vai Nhân viên check-in, theo email (không phân biệt hoa
    /// thường). Tài khoản vai khác coi như không có, để BTC không dò được email khách hàng.
    /// </summary>
    private Task<StaffAccount?> FindActiveStaffAsync(string email, CancellationToken cancellationToken)
    {
        var normalizedEmail = email.Trim().ToUpperInvariant();
        var staffRole = SystemRoles.CheckInStaff.ToUpperInvariant();
        return (
            from user in _dbContext.Users.AsNoTracking()
            where user.NormalizedEmail == normalizedEmail
                && user.IsActive
                && (
                    from userRole in _dbContext.UserRoles
                    join role in _dbContext.Roles on userRole.RoleId equals role.Id
                    where userRole.UserId == user.Id && role.NormalizedName == staffRole
                    select userRole.UserId
                ).Any()
            select new StaffAccount(user.Id, user.Email, user.FullName)
        ).SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<EventStaffError> AuthorizeAsync(
        Guid eventId,
        Guid currentUserId,
        bool isPlatformAdmin,
        CancellationToken cancellationToken)
    {
        if (isPlatformAdmin)
        {
            // UC20: Admin có thể thực hiện cho mọi sự kiện.
            return await _dbContext.Events.AnyAsync(x => x.Id == eventId, cancellationToken)
                ? EventStaffError.None
                : EventStaffError.NotFound;
        }

        var membership = await _authorizer.GetMembershipForEventAsync(
            eventId,
            currentUserId,
            cancellationToken);

        if (membership is null)
        {
            return EventStaffError.NotFound;
        }

        return OrganizationPermissions.CanManageEvents(membership.Role)
            ? EventStaffError.None
            : EventStaffError.Forbidden;
    }

    private IQueryable<EventStaffAssignmentResponse> AssignmentQuery() =>
        from assignment in _dbContext.EventStaffAssignments.AsNoTracking()
        join user in _dbContext.Users.AsNoTracking()
            on assignment.StaffUserId equals user.Id
        select new EventStaffAssignmentResponse
        {
            Id = assignment.Id,
            EventId = assignment.EventId,
            StaffUserId = user.Id,
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            Note = assignment.Note,
            IsActive = assignment.IsActive,
            AssignedAt = assignment.AssignedAt
        };

    private Task<EventStaffAssignmentResponse> MapAsync(
        Guid assignmentId,
        CancellationToken cancellationToken) =>
        AssignmentQuery().SingleAsync(x => x.Id == assignmentId, cancellationToken);
}
