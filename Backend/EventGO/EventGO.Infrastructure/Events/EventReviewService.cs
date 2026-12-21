using EventGO.Application.Auditing;
using EventGO.Application.Events;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventGO.Infrastructure.Events;

public sealed class EventReviewService : IEventReviewService
{
    private const string MissingReasonMessage = "Vui lòng nhập lý do từ chối.";

    private readonly EventGoDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly IAdminAuditLogger _auditLogger;
    private readonly IEventApprovalNotifier _notifier;
    private readonly ILogger<EventReviewService> _logger;

    public EventReviewService(
        EventGoDbContext dbContext,
        TimeProvider timeProvider,
        IAdminAuditLogger auditLogger,
        IEventApprovalNotifier notifier,
        ILogger<EventReviewService> logger)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _auditLogger = auditLogger;
        _notifier = notifier;
        _logger = logger;
    }

    public async Task<List<ManagedEventResponse>> GetForReviewAsync(
        EventStatus filter,
        CancellationToken cancellationToken = default)
    {
        var events = await EventReadModel.LoadAsync(
            _dbContext,
            _dbContext.Events.Where(x => x.Status == filter),
            cancellationToken);

        // Hàng chờ duyệt: sự kiện gửi trước được xử lý trước.
        return filter == EventStatus.PendingApproval
            ? events.OrderBy(x => x.CreatedAt).ToList()
            : events.OrderByDescending(x => x.LastReviewedAt ?? x.CreatedAt).ToList();
    }

    public Task<int> CountPendingAsync(CancellationToken cancellationToken = default) =>
        _dbContext.Events.CountAsync(
            x => x.Status == EventStatus.PendingApproval,
            cancellationToken);

    public async Task<EventResult<ManagedEventResponse>> ApproveAsync(
        Guid eventId,
        Guid adminUserId,
        ReviewEventRequest request,
        CancellationToken cancellationToken = default)
    {
        var evt = await _dbContext.Events
            .SingleOrDefaultAsync(x => x.Id == eventId, cancellationToken);

        if (evt is null)
        {
            return new(null, EventError.NotFound);
        }

        if (!EventStatusTransitions.CanTransition(evt.Status, EventStatus.Published))
        {
            return new(null, EventError.InvalidStatus);
        }

        var now = _timeProvider.GetUtcNow();
        var errors = new List<string>();
        if (evt.EndsAt <= now)
        {
            errors.Add("Sự kiện đã kết thúc, không thể duyệt.");
        }

        // Loại vé có thể bị tắt qua API ticket-types trong lúc chờ duyệt.
        if (!await _dbContext.TicketTypes.AnyAsync(
                x => x.EventId == evt.Id && x.IsActive,
                cancellationToken))
        {
            errors.Add("Sự kiện phải có ít nhất một loại vé đang mở.");
        }

        if (errors.Count > 0)
        {
            return new(null, EventError.Invalid, errors);
        }

        // BR01, UC23 bước 5: duyệt là xuất bản ngay. Duyệt lại sau khi sửa
        // (FR17) giữ thời điểm xuất bản lần đầu.
        evt.Status = EventStatus.Published;
        evt.PublishedAt ??= now;
        evt.UpdatedAt = now;

        return await SaveReviewAsync(
            evt,
            adminUserId,
            EventStatus.PendingApproval,
            request.Note?.Trim() is { Length: > 0 } note ? note : "Đã duyệt.",
            now,
            cancellationToken);
    }

    public async Task<EventResult<ManagedEventResponse>> RejectAsync(
        Guid eventId,
        Guid adminUserId,
        ReviewEventRequest request,
        CancellationToken cancellationToken = default)
    {
        var reason = request.Note?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            return new(null, EventError.Invalid, [MissingReasonMessage]);
        }

        var evt = await _dbContext.Events
            .SingleOrDefaultAsync(x => x.Id == eventId, cancellationToken);

        if (evt is null)
        {
            return new(null, EventError.NotFound);
        }

        if (!EventStatusTransitions.CanTransition(evt.Status, EventStatus.Rejected))
        {
            return new(null, EventError.InvalidStatus);
        }

        var now = _timeProvider.GetUtcNow();
        evt.Status = EventStatus.Rejected;
        evt.UpdatedAt = now;

        return await SaveReviewAsync(
            evt,
            adminUserId,
            EventStatus.PendingApproval,
            reason,
            now,
            cancellationToken);
    }

    private async Task<EventResult<ManagedEventResponse>> SaveReviewAsync(
        Event evt,
        Guid adminUserId,
        EventStatus fromStatus,
        string note,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // Ghi chú duyệt gần nhất (cùng cách EventReadModel tính LastReviewNote),
        // đọc trước khi thêm dòng lịch sử mới để làm giá trị "trước" của nhật ký.
        var previousReviewNote = (await _dbContext.EventApprovalHistories
                .AsNoTracking()
                .Where(x => x.EventId == evt.Id
                    && x.FromStatus == EventStatus.PendingApproval)
                .Select(x => new { x.Note, x.CreatedAt })
                .ToListAsync(cancellationToken))
            .MaxBy(x => x.CreatedAt)?.Note;

        _dbContext.EventApprovalHistories.Add(new EventApprovalHistory
        {
            EventId = evt.Id,
            FromStatus = fromStatus,
            ToStatus = evt.Status,
            ActionByUserId = adminUserId,
            Note = note,
            CreatedAt = now
        });

        _auditLogger.Add(
            adminUserId,
            evt.Status == EventStatus.Rejected
                ? AdminAuditActions.EventReject
                : AdminAuditActions.EventApprove,
            AdminAuditTargets.Event,
            evt.Id.ToString(),
            new { status = fromStatus.ToString(), lastReviewNote = previousReviewNote },
            new { status = evt.Status.ToString(), lastReviewNote = note },
            evt.Status == EventStatus.Rejected ? note : null);

        var saved = await SaveAndLoadAsync(evt, cancellationToken);
        if (saved.Data is not null)
        {
            // Quyết định đã lưu: client hủy request cũng không bỏ thông báo (NFR12).
            await NotifyOrganizerAsync(evt, note, CancellationToken.None);
        }

        return saved;
    }

    /// <summary>
    /// FR50, UC23: sau khi lưu xong, báo kết quả duyệt cho Owner/Manager còn
    /// hoạt động của tổ chức. Lỗi gửi chỉ ghi log, không đổi kết quả (NFR12).
    /// </summary>
    private async Task NotifyOrganizerAsync(
        Event evt,
        string note,
        CancellationToken cancellationToken)
    {
        try
        {
            var organizationName = await _dbContext.Organizations
                .AsNoTracking()
                .Where(x => x.Id == evt.OrganizationId)
                .Select(x => x.Name)
                .SingleAsync(cancellationToken);

            var recipients = (await (
                    from member in _dbContext.OrganizationMembers.AsNoTracking()
                    join user in _dbContext.Users.AsNoTracking()
                        on member.UserId equals user.Id
                    where member.OrganizationId == evt.OrganizationId
                        && member.IsActive
                        && user.IsActive
                        && (member.Role == OrganizationMemberRole.Owner
                            || member.Role == OrganizationMemberRole.Manager)
                        && user.Email != null
                        && user.Email != ""
                    select user.Email!)
                .ToListAsync(cancellationToken))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            await _notifier.NotifyOrganizerAsync(
                new EventReviewedNotification(
                    evt.Id,
                    evt.Title,
                    organizationName,
                    evt.Status == EventStatus.Rejected ? "Rejected" : "Approved",
                    note,
                    recipients),
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(
                exception,
                "Không gửi được thông báo kết quả duyệt sự kiện {EventId} cho Ban tổ chức.",
                evt.Id);
        }
    }

    public async Task<EventResult<HideEventResponse>> HideAsync(
        Guid eventId,
        Guid adminUserId,
        ReviewEventRequest request,
        CancellationToken cancellationToken = default)
    {
        var reason = request.Note?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            return new(null, EventError.Invalid, [MissingReasonMessage]);
        }

        var evt = await _dbContext.Events
            .SingleOrDefaultAsync(x => x.Id == eventId, cancellationToken);

        if (evt is null)
        {
            return new(null, EventError.NotFound);
        }

        if (!EventStatusTransitions.CanTransition(evt.Status, EventStatus.Hidden))
        {
            return new(null, EventError.InvalidStatus);
        }

        var now = _timeProvider.GetUtcNow();
        var fromStatus = evt.Status;
        evt.Status = EventStatus.Hidden;
        evt.UpdatedAt = now;

        _dbContext.EventApprovalHistories.Add(new EventApprovalHistory
        {
            EventId = evt.Id,
            FromStatus = fromStatus,
            ToStatus = EventStatus.Hidden,
            ActionByUserId = adminUserId,
            Note = reason,
            CreatedAt = now
        });

        _auditLogger.Add(
            adminUserId,
            AdminAuditActions.EventHide,
            AdminAuditTargets.Event,
            evt.Id.ToString(),
            new { status = fromStatus.ToString() },
            new { status = EventStatus.Hidden.ToString() },
            reason);

        var saved = await SaveAndLoadAsync(evt, cancellationToken);
        if (saved.Data is null)
        {
            return new(null, saved.Error);
        }

        var paidOrderCount = await _dbContext.Orders.CountAsync(
            x => x.EventId == evt.Id && x.Status == OrderStatus.Paid,
            cancellationToken);

        return new(new HideEventResponse(saved.Data, paidOrderCount), EventError.None);
    }

    private async Task<EventResult<ManagedEventResponse>> SaveAndLoadAsync(
        Event evt,
        CancellationToken cancellationToken)
    {
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // RowVersion: Admin khác vừa duyệt/từ chối, hoặc người tạo vừa sửa.
            _dbContext.ChangeTracker.Clear();
            return new(null, EventError.Conflict);
        }

        var response = (await EventReadModel.LoadAsync(
            _dbContext,
            _dbContext.Events.Where(x => x.Id == evt.Id),
            cancellationToken)).Single();

        return new(response, EventError.None);
    }
}
