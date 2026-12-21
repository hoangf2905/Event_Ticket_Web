using EventGO.Application.Authorization;
using EventGO.Application.Events;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Infrastructure.Events;

/// <summary>
/// Tạo/sửa sự kiện và các bước đổi trạng thái do tổ chức thực hiện
/// (gửi duyệt, xuất bản, hủy). Duyệt/từ chối nằm ở EventReviewService.
/// </summary>
public sealed class EventService : IEventService
{
    private readonly EventGoDbContext _dbContext;
    private readonly IOrganizationAuthorizer _authorizer;
    private readonly IEventApprovalNotifier _notifier;
    private readonly IEventChangeNotifier _changeNotifier;
    private readonly TimeProvider _timeProvider;

    public EventService(
        EventGoDbContext dbContext,
        IOrganizationAuthorizer authorizer,
        IEventApprovalNotifier notifier,
        IEventChangeNotifier changeNotifier,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _authorizer = authorizer;
        _notifier = notifier;
        _changeNotifier = changeNotifier;
        _timeProvider = timeProvider;
    }

    public async Task<EventResult<ManagedEventResponse>> CreateAndSubmitAsync(
        Guid currentUserId,
        SaveEventRequest request,
        CancellationToken cancellationToken = default)
    {
        var validationErrors = Validate(request, request.TicketTypes ?? []);
        if (request.TicketTypes is not { Count: > 0 })
        {
            validationErrors.Add("Sự kiện phải có ít nhất một loại vé.");
        }

        validationErrors.AddRange(
            await ValidateImagesAsync(currentUserId, existingEvent: null, request, cancellationToken));

        if (validationErrors.Count > 0)
        {
            return new(null, EventError.Invalid, validationErrors);
        }

        if (!await CategoryIsActiveAsync(request.CategoryId, cancellationToken))
        {
            return new(null, EventError.CategoryNotFound);
        }

        Guid organizationId;
        if (request.OrganizationId is { } requestedOrganizationId)
        {
            var accessError = await CheckOrganizationAccessAsync(
                requestedOrganizationId,
                currentUserId,
                cancellationToken);
            if (accessError != EventError.None)
            {
                return new(null, accessError);
            }

            organizationId = requestedOrganizationId;
        }
        else
        {
            var personalOrganizationId = await GetOrCreatePersonalOrganizationAsync(
                currentUserId,
                request,
                cancellationToken);

            if (personalOrganizationId is null)
            {
                // Tổ chức cá nhân đã bị khóa.
                return new(null, EventError.Forbidden);
            }

            organizationId = personalOrganizationId.Value;
        }

        // Tạo nháp rồi gửi duyệt ngay trong cùng một lần lưu:
        // lịch sử ghi bước Draft → PendingApproval.
        var now = _timeProvider.GetUtcNow();
        var evt = NewEvent(organizationId, currentUserId, request, now);
        evt.Status = EventStatus.PendingApproval;
        _dbContext.Events.Add(evt);
        AddEventImages(evt.Id, request.DetailImages, now);
        AddTicketTypes(evt.Id, request.TicketTypes!);
        AddHistory(evt, EventStatus.Draft, currentUserId, "Gửi duyệt sự kiện mới.", now);

        await _dbContext.SaveChangesAsync(cancellationToken);

        var response = await LoadManagedAsync(evt.Id, cancellationToken);
        await _notifier.NotifyAdminsAsync(
            ToNotification(response, isResubmission: false),
            // Dữ liệu đã lưu: client hủy request cũng không bỏ thông báo (NFR12).
            CancellationToken.None);

        return new(response, EventError.None);
    }

    public async Task<EventResult<ManagedEventResponse>> CreateDraftAsync(
        Guid organizationId,
        Guid currentUserId,
        EventDetailsRequest request,
        CancellationToken cancellationToken = default)
    {
        var accessError = await CheckOrganizationAccessAsync(
            organizationId,
            currentUserId,
            cancellationToken);
        if (accessError != EventError.None)
        {
            return new(null, accessError);
        }

        var validationErrors = Validate(request, request.TicketTypes ?? []);
        validationErrors.AddRange(
            await ValidateImagesAsync(currentUserId, existingEvent: null, request, cancellationToken));
        if (validationErrors.Count > 0)
        {
            return new(null, EventError.Invalid, validationErrors);
        }

        if (!await CategoryIsActiveAsync(request.CategoryId, cancellationToken))
        {
            return new(null, EventError.CategoryNotFound);
        }

        var now = _timeProvider.GetUtcNow();
        var evt = NewEvent(organizationId, currentUserId, request, now);
        _dbContext.Events.Add(evt);
        AddEventImages(evt.Id, request.DetailImages, now);
        AddTicketTypes(evt.Id, request.TicketTypes ?? []);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new(await LoadManagedAsync(evt.Id, cancellationToken), EventError.None);
    }

    public async Task<EventResult<ManagedEventResponse>> UpdateAsync(
        Guid eventId,
        Guid currentUserId,
        EventDetailsRequest request,
        CancellationToken cancellationToken = default)
    {
        var accessError = await CheckEventAccessAsync(eventId, currentUserId, cancellationToken);
        if (accessError != EventError.None)
        {
            return new(null, accessError);
        }

        var evt = await _dbContext.Events
            .SingleAsync(x => x.Id == eventId, cancellationToken);

        // Đang chờ duyệt, đã hủy, đã kết thúc...: không sửa được.
        if (!EventStatusTransitions.IsEditable(evt.Status))
        {
            return new(null, EventError.InvalidStatus);
        }

        // Đã từng xuất bản (kể cả đang tạm dừng, hay bị từ chối sau khi sửa) hoặc
        // đã phát sinh đặt vé: hạng vé chỉ sửa qua API hạng vé (có kiểm tra số đã bán).
        if (request.TicketTypes is not null
            && (evt.Status is EventStatus.Published or EventStatus.Paused
                || evt.PublishedAt is not null
                || await HasAnyBookingAsync(evt.Id, cancellationToken)))
        {
            return new(null, EventError.TicketTypesLocked);
        }

        // Không gửi loại vé: các loại vé hiện có vẫn phải hợp lệ với thời gian mới.
        var ticketTypesToCheck = request.TicketTypes
            ?? await _dbContext.TicketTypes
                .AsNoTracking()
                .Where(x => x.EventId == eventId && x.IsActive)
                .Select(x => new TicketTypeRequest
                {
                    Name = x.Name,
                    Price = x.Price,
                    TotalQuantity = x.TotalQuantity,
                    MaxQuantityPerOrder = x.MaxQuantityPerOrder,
                    SaleStartsAt = x.SaleStartsAt,
                    SaleEndsAt = x.SaleEndsAt
                })
                .ToListAsync(cancellationToken);

        var validationErrors = Validate(request, ticketTypesToCheck);
        validationErrors.AddRange(
            await ValidateImagesAsync(currentUserId, evt, request, cancellationToken));
        if (validationErrors.Count > 0)
        {
            return new(null, EventError.Invalid, validationErrors);
        }

        if (!await CategoryIsActiveAsync(request.CategoryId, cancellationToken))
        {
            return new(null, EventError.CategoryNotFound);
        }

        // FR17, BR02: đổi thông tin quan trọng thì ngừng bán, chờ duyệt lại.
        // Vé đã bán vẫn hợp lệ (soát vé chỉ chặn sự kiện đã hủy).
        var isPublic = evt.Status is EventStatus.Published or EventStatus.Paused;
        var requiresReapproval = isPublic && EventChangePolicy.RequiresReapproval(evt, request);
        var previousSnapshot = CaptureSnapshot(evt);
        var changedFields = GetImportantChangedFields(previousSnapshot, request);

        await using var transaction =
            await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var now = _timeProvider.GetUtcNow();
            evt.CategoryId = request.CategoryId;
            evt.UpdatedAt = now;
            ApplyFields(evt, request);

            if (requiresReapproval)
            {
                var fromStatus = evt.Status;
                evt.Status = EventStatus.PendingApproval;
                AddHistory(evt, fromStatus, currentUserId, EventChangePolicy.ReapprovalNote, now);
            }

            if (request.DetailImages is not null)
            {
                var oldImages = await _dbContext.EventImages
                    .Where(x => x.EventId == evt.Id)
                    .ToListAsync(cancellationToken);
                if (oldImages.Count > 0)
                {
                    _dbContext.EventImages.RemoveRange(oldImages);
                    await _dbContext.SaveChangesAsync(cancellationToken);
                }

                AddEventImages(evt.Id, request.DetailImages, now);
            }

            if (request.TicketTypes is not null)
            {
                // Draft/Rejected chưa từng công khai nên chưa có giữ chỗ/đơn hàng:
                // thay toàn bộ loại vé. Xóa trước, lưu, rồi thêm mới để không
                // vướng unique index (EventId, Name).
                var oldTicketTypes = await _dbContext.TicketTypes
                    .Where(x => x.EventId == evt.Id)
                    .ToListAsync(cancellationToken);
                _dbContext.TicketTypes.RemoveRange(oldTicketTypes);
                await _dbContext.SaveChangesAsync(cancellationToken);

                AddTicketTypes(evt.Id, request.TicketTypes);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Sự kiện vừa được gửi duyệt/đổi trạng thái trong lúc đang sửa.
            await transaction.RollbackAsync(cancellationToken);
            _dbContext.ChangeTracker.Clear();
            return new(null, EventError.Conflict);
        }

        var response = await LoadManagedAsync(evt.Id, cancellationToken);
        if (requiresReapproval)
        {
            await _notifier.NotifyAdminsAsync(
                ToNotification(response, isResubmission: true),
                // Dữ liệu đã lưu: client hủy request cũng không bỏ thông báo (NFR12).
                CancellationToken.None);
        }

        if (changedFields.Count > 0 && await HasPaidOrdersAsync(evt.Id, CancellationToken.None))
        {
            await TryNotifyEventUpdatedAsync(
                new EventUpdatedNotification(
                    evt.Id,
                    previousSnapshot,
                    CaptureSnapshot(evt),
                    changedFields));
        }

        return new(response, EventError.None);
    }

    public async Task<EventResult<ManagedEventResponse>> SubmitAsync(
        Guid eventId,
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        var (evt, error) = await LoadForTransitionAsync(
            eventId,
            currentUserId,
            EventStatus.PendingApproval,
            cancellationToken);
        if (evt is null)
        {
            return new(null, error);
        }

        // Published/Paused → Chờ duyệt chỉ xảy ra khi sửa thông tin quan trọng (UpdateAsync).
        if (evt.Status is not (EventStatus.Draft or EventStatus.Rejected))
        {
            return new(null, EventError.InvalidStatus);
        }

        var now = _timeProvider.GetUtcNow();
        var errors = new List<string>();
        if (evt.StartsAt <= now)
        {
            errors.Add("Thời gian bắt đầu phải ở tương lai.");
        }

        if (!await HasActiveTicketTypeAsync(evt.Id, cancellationToken))
        {
            errors.Add("Sự kiện phải có ít nhất một loại vé.");
        }

        if (errors.Count > 0)
        {
            return new(null, EventError.Invalid, errors);
        }

        // Thể loại có thể bị Admin tắt sau khi tạo nháp.
        if (!await CategoryIsActiveAsync(evt.CategoryId, cancellationToken))
        {
            return new(null, EventError.CategoryNotFound);
        }

        var isResubmission = evt.Status == EventStatus.Rejected;
        var result = await ChangeStatusAsync(
            evt,
            EventStatus.PendingApproval,
            currentUserId,
            isResubmission ? "Gửi duyệt lại sau khi chỉnh sửa." : "Gửi duyệt sự kiện.",
            now,
            cancellationToken);

        if (result.Data is not null)
        {
            await _notifier.NotifyAdminsAsync(
                ToNotification(result.Data, isResubmission),
                // Dữ liệu đã lưu: client hủy request cũng không bỏ thông báo (NFR12).
                CancellationToken.None);
        }

        return result;
    }

    public async Task<EventResult<ManagedEventResponse>> PublishAsync(
        Guid eventId,
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        var (evt, error) = await LoadForTransitionAsync(
            eventId,
            currentUserId,
            EventStatus.Published,
            cancellationToken);
        if (evt is null)
        {
            return new(null, error);
        }

        // BR01: Chờ duyệt → Published chỉ qua Admin duyệt; Paused → Published qua resume.
        // BTC chỉ tự xuất bản sự kiện Approved (dữ liệu cũ).
        if (evt.Status != EventStatus.Approved)
        {
            return new(null, EventError.InvalidStatus);
        }

        var now = _timeProvider.GetUtcNow();
        var errors = new List<string>();
        if (evt.EndsAt <= now)
        {
            errors.Add("Sự kiện đã kết thúc, không thể xuất bản.");
        }

        // Loại vé có thể bị tắt qua API ticket-types sau khi được duyệt.
        if (!await HasActiveTicketTypeAsync(evt.Id, cancellationToken))
        {
            errors.Add("Sự kiện phải có ít nhất một loại vé đang mở.");
        }

        if (errors.Count > 0)
        {
            return new(null, EventError.Invalid, errors);
        }

        evt.PublishedAt = now;
        return await ChangeStatusAsync(
            evt,
            EventStatus.Published,
            currentUserId,
            "Xuất bản sự kiện.",
            now,
            cancellationToken);
    }

    public Task<EventResult<ManagedEventResponse>> PauseAsync(
        Guid eventId,
        Guid currentUserId,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(eventId, currentUserId, EventStatus.Paused, "Tạm dừng bán vé.", cancellationToken);

    public Task<EventResult<ManagedEventResponse>> ResumeAsync(
        Guid eventId,
        Guid currentUserId,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(eventId, currentUserId, EventStatus.Published, "Tiếp tục bán vé.", cancellationToken, requireFrom: EventStatus.Paused);

    /// <summary>
    /// Đổi trạng thái đơn giản (kiểm tra quyền + luồng). requireFrom chặn
    /// dùng nhầm, vd. resume không được thay cho publish của sự kiện Approved.
    /// </summary>
    private async Task<EventResult<ManagedEventResponse>> TransitionAsync(
        Guid eventId,
        Guid currentUserId,
        EventStatus targetStatus,
        string note,
        CancellationToken cancellationToken,
        EventStatus? requireFrom = null)
    {
        var (evt, error) = await LoadForTransitionAsync(
            eventId,
            currentUserId,
            targetStatus,
            cancellationToken);
        if (evt is null)
        {
            return new(null, error);
        }

        if (requireFrom is { } from && evt.Status != from)
        {
            return new(null, EventError.InvalidStatus);
        }

        return await ChangeStatusAsync(
            evt,
            targetStatus,
            currentUserId,
            note,
            _timeProvider.GetUtcNow(),
            cancellationToken);
    }

    public async Task<EventResult<ManagedEventResponse>> DeleteAsync(
        Guid eventId,
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        var accessError = await CheckEventAccessAsync(eventId, currentUserId, cancellationToken);
        if (accessError != EventError.None)
        {
            return new(null, accessError);
        }

        // Serializable: không để giữ chỗ mới chen vào giữa lúc kiểm tra và xóa.
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        try
        {
            // FR67: sự kiện Admin đã ẩn chỉ còn đường Hủy, giữ lại lý do ẩn.
            var status = await _dbContext.Events
                .Where(x => x.Id == eventId)
                .Select(x => x.Status)
                .SingleAsync(cancellationToken);
            if (status == EventStatus.Hidden)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(null, EventError.InvalidStatus);
            }

            var now = _timeProvider.GetUtcNow();

            // FR20, BR10: đã có vé bán (hoặc có thể đã thu tiền) thì chỉ được hủy sự kiện.
            if (await HasSoldTicketsAsync(eventId, now, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(null, EventError.HasSales);
            }

            // Giữ chỗ/đơn đang chờ thanh toán có thể thành vé bán (UC08): chờ hết hạn.
            if (await HasPendingOrdersAsync(eventId, now, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new(null, EventError.HasPendingOrders);
            }

            // UC14 3C: chưa có vé bán thì xóa sự kiện, kèm các giữ chỗ/đơn đã hết hạn
            // hoặc đã hủy mà không có tiền (giao dịch thất bại/đã hủy).
            // Các khóa ngoại đều NoAction: xóa bảng con trước.
            await _dbContext.Payments
                .Where(x => _dbContext.Orders.Any(o => o.Id == x.OrderId && o.EventId == eventId))
                .ExecuteDeleteAsync(cancellationToken);
            await _dbContext.OrderItems
                .Where(x => _dbContext.Orders.Any(o => o.Id == x.OrderId && o.EventId == eventId))
                .ExecuteDeleteAsync(cancellationToken);
            await _dbContext.Orders.Where(x => x.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
            await _dbContext.ReservationItems
                .Where(x => _dbContext.Reservations.Any(r => r.Id == x.ReservationId && r.EventId == eventId))
                .ExecuteDeleteAsync(cancellationToken);
            await _dbContext.Reservations.Where(x => x.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
            // Lượt quét bất thường không có vé bán (vé giả) không giữ sự kiện lại.
            await _dbContext.CheckInAnomalies.Where(x => x.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
            await _dbContext.EventStaffAssignments.Where(x => x.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
            await _dbContext.SavedEvents.Where(x => x.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
            await _dbContext.EventImages.Where(x => x.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
            await _dbContext.EventDocuments.Where(x => x.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
            await _dbContext.EventApprovalHistories.Where(x => x.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
            await _dbContext.TicketTypes.Where(x => x.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
            await _dbContext.Events.Where(x => x.Id == eventId).ExecuteDeleteAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is DbUpdateException or System.Data.Common.DbException)
        {
            // Giữ chỗ vừa được tạo (vướng khóa ngoại) hoặc xung đột khóa: thử lại sau.
            await transaction.RollbackAsync(cancellationToken);
            return new(null, EventError.HasPendingOrders);
        }

        return new(null, EventError.None);
    }

    /// <summary>Có bất kỳ giữ chỗ/đơn nào (kể cả đã hết hạn) tham chiếu tới hạng vé.</summary>
    private async Task<bool> HasAnyBookingAsync(Guid eventId, CancellationToken cancellationToken) =>
        await _dbContext.Reservations.AnyAsync(x => x.EventId == eventId, cancellationToken)
        || await _dbContext.Orders.AnyAsync(x => x.EventId == eventId, cancellationToken)
        || await _dbContext.TicketTypes.AnyAsync(
            x => x.EventId == eventId && (x.SoldQuantity > 0 || x.ReservedQuantity > 0),
            cancellationToken);

    /// <summary>
    /// Đã có vé bán hoặc đã/có thể đã thu tiền: đơn đã thanh toán/đã hoàn tiền, giao dịch
    /// thành công/đã hoàn (kể cả "đã thu tiền – chưa cấp vé", UC08 ngoại lệ 2), số đã bán &gt; 0,
    /// hoặc giao dịch còn mở mà đơn đã quá hạn (tiền có thể về muộn; Admin xử lý ở UC24).
    /// </summary>
    private async Task<bool> HasSoldTicketsAsync(
        Guid eventId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await _dbContext.Orders.AnyAsync(
            x => x.EventId == eventId && (x.Status == OrderStatus.Paid || x.Status == OrderStatus.Refunded),
            cancellationToken)
        || await _dbContext.Payments.AnyAsync(
            x => (x.Status == PaymentStatus.Succeeded
                    || x.Status == PaymentStatus.Refunded
                    || x.Status == PaymentStatus.Pending)
                && _dbContext.Orders.Any(o => o.Id == x.OrderId
                    && o.EventId == eventId
                    && (x.Status != PaymentStatus.Pending || o.ExpiresAt <= now)),
            cancellationToken)
        || await _dbContext.TicketTypes.AnyAsync(
            x => x.EventId == eventId && x.SoldQuantity > 0,
            cancellationToken);

    /// <summary>
    /// Đang trong thời gian giữ chỗ: giữ chỗ còn hiệu lực/chưa được nhả, hoặc đơn chờ
    /// thanh toán chưa quá hạn (kể cả giao dịch đang mở của đơn đó).
    /// Hệ thống chưa chuyển đơn sang Expired nên xét theo ExpiresAt.
    /// </summary>
    private async Task<bool> HasPendingOrdersAsync(
        Guid eventId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await _dbContext.Reservations.AnyAsync(
            x => x.EventId == eventId && x.Status == ReservationStatus.Active,
            cancellationToken)
        || await _dbContext.Orders.AnyAsync(
            x => x.EventId == eventId && x.Status == OrderStatus.PendingPayment && x.ExpiresAt > now,
            cancellationToken)
        || await _dbContext.TicketTypes.AnyAsync(
            x => x.EventId == eventId && x.ReservedQuantity > 0,
            cancellationToken);

    public async Task<EventResult<ManagedEventResponse>> CancelAsync(
        Guid eventId,
        Guid currentUserId,
        CancelEventRequest request,
        CancellationToken cancellationToken = default)
    {
        var (evt, error) = await LoadForTransitionAsync(
            eventId,
            currentUserId,
            EventStatus.Cancelled,
            cancellationToken);
        if (evt is null)
        {
            return new(null, error);
        }

        // UC16 ngoại lệ 1: sự kiện đã kết thúc thì từ chối hủy.
        var now = _timeProvider.GetUtcNow();
        if (evt.EndsAt <= now)
        {
            return new(null, EventError.InvalidStatus);
        }

        // Chưa có chính sách hoàn tiền: không hủy khi đã có vé giữ chỗ/bán.
        var hasCommittedTickets = await _dbContext.TicketTypes.AnyAsync(
            x => x.EventId == evt.Id && (x.SoldQuantity > 0 || x.ReservedQuantity > 0),
            cancellationToken);
        if (hasCommittedTickets)
        {
            return new(null, EventError.TicketsSold);
        }

        var reason = request.Reason?.Trim() is { Length: > 0 } trimmed ? trimmed : "Hủy sự kiện.";
        var result = await ChangeStatusAsync(
            evt,
            EventStatus.Cancelled,
            currentUserId,
            reason,
            now,
            cancellationToken);

        if (result.Error == EventError.None && await HasPaidOrdersAsync(evt.Id, CancellationToken.None))
        {
            await TryNotifyEventCancelledAsync(
                new EventCancelledNotification(
                    evt.Id,
                    evt.Title,
                    evt.StartsAt,
                    evt.EndsAt,
                    evt.VenueName,
                    evt.Address,
                    evt.City,
                    reason));
        }

        return result;
    }

    /// <summary>
    /// Kiểm tra quyền Owner/Manager trên tổ chức sở hữu sự kiện và luồng trạng thái.
    /// </summary>
    private async Task<(Event? Event, EventError Error)> LoadForTransitionAsync(
        Guid eventId,
        Guid currentUserId,
        EventStatus targetStatus,
        CancellationToken cancellationToken)
    {
        var accessError = await CheckEventAccessAsync(eventId, currentUserId, cancellationToken);
        if (accessError != EventError.None)
        {
            return (null, accessError);
        }

        var evt = await _dbContext.Events
            .SingleAsync(x => x.Id == eventId, cancellationToken);

        return EventStatusTransitions.CanTransition(evt.Status, targetStatus)
            ? (evt, EventError.None)
            : (null, EventError.InvalidStatus);
    }

    private async Task<EventResult<ManagedEventResponse>> ChangeStatusAsync(
        Event evt,
        EventStatus targetStatus,
        Guid currentUserId,
        string note,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var fromStatus = evt.Status;
        evt.Status = targetStatus;
        evt.UpdatedAt = now;
        AddHistory(evt, fromStatus, currentUserId, note, now);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // RowVersion: người khác vừa đổi trạng thái hoặc sửa sự kiện.
            _dbContext.ChangeTracker.Clear();
            return new(null, EventError.Conflict);
        }

        return new(await LoadManagedAsync(evt.Id, cancellationToken), EventError.None);
    }

    private async Task<EventError> CheckOrganizationAccessAsync(
        Guid organizationId,
        Guid currentUserId,
        CancellationToken cancellationToken)
    {
        var membership = await _authorizer.GetMembershipAsync(
            organizationId,
            currentUserId,
            cancellationToken);

        return ToAccessError(membership);
    }

    private async Task<EventError> CheckEventAccessAsync(
        Guid eventId,
        Guid currentUserId,
        CancellationToken cancellationToken)
    {
        var membership = await _authorizer.GetMembershipForEventAsync(
            eventId,
            currentUserId,
            cancellationToken);

        return ToAccessError(membership);
    }

    // Không thuộc tổ chức → 404 (không lộ sự tồn tại); Staff → 403.
    private static EventError ToAccessError(OrganizationMembership? membership) =>
        membership is null
            ? EventError.NotFound
            : OrganizationPermissions.CanManageEvents(membership.Role)
                ? EventError.None
                : EventError.Forbidden;

    /// <summary>
    /// Tổ chức cá nhân của người dùng, tự tạo ở lần đầu.
    /// Trả null nếu tổ chức cá nhân đã bị khóa.
    /// </summary>
    private async Task<Guid?> GetOrCreatePersonalOrganizationAsync(
        Guid userId,
        SaveEventRequest request,
        CancellationToken cancellationToken)
    {
        var existing = await FindPersonalOrganizationAsync(userId, cancellationToken);
        if (existing is not null)
        {
            return existing.Value.IsActive ? existing.Value.Id : null;
        }

        var user = await _dbContext.Users
            .AsNoTracking()
            .SingleAsync(x => x.Id == userId, cancellationToken);

        var organization = new Organization
        {
            Name = Truncate(
                string.IsNullOrWhiteSpace(request.OrganizerName)
                    ? user.FullName
                    : request.OrganizerName.Trim(),
                200),
            Description = request.OrganizerInfo?.Trim() ?? string.Empty,
            ContactEmail = user.Email ?? string.Empty,
            ContactPhone = user.PhoneNumber ?? string.Empty,
            Address = string.Empty,
            PersonalOwnerUserId = user.Id
        };

        _dbContext.Organizations.Add(organization);
        _dbContext.OrganizationMembers.Add(new OrganizationMember
        {
            OrganizationId = organization.Id,
            UserId = user.Id,
            Role = OrganizationMemberRole.Owner
        });

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return organization.Id;
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            // Hai sự kiện đầu tiên được tạo cùng lúc: request kia đã tạo
            // tổ chức cá nhân trước, dùng lại tổ chức đó.
            _dbContext.ChangeTracker.Clear();
            var created = await FindPersonalOrganizationAsync(userId, cancellationToken);
            return created is { IsActive: true } ? created.Value.Id : null;
        }
    }

    private async Task<(Guid Id, bool IsActive)?> FindPersonalOrganizationAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var row = await _dbContext.Organizations
            .AsNoTracking()
            .Where(x => x.PersonalOwnerUserId == userId)
            .Select(x => new { x.Id, x.IsActive })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : (row.Id, row.IsActive);
    }

    private List<string> Validate(
        EventDetailsRequest request,
        IReadOnlyCollection<TicketTypeRequest> ticketTypes)
    {
        var errors = new List<string>();
        var now = _timeProvider.GetUtcNow();

        if (string.IsNullOrWhiteSpace(request.Description))
        {
            errors.Add("Thông tin sự kiện không được để trống.");
        }

        if (request.StartsAt <= now)
        {
            errors.Add("Thời gian bắt đầu phải ở tương lai.");
        }

        if (request.EndsAt <= request.StartsAt)
        {
            errors.Add("Thời gian kết thúc phải sau thời gian bắt đầu.");
        }

        var duplicateNames = ticketTypes
            .GroupBy(x => x.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(x => x.Count() > 1)
            .Select(x => x.Key)
            .ToList();
        if (duplicateNames.Count > 0)
        {
            errors.Add($"Tên loại vé bị trùng: {string.Join(", ", duplicateNames)}.");
        }

        foreach (var ticketType in ticketTypes)
        {
            var name = ticketType.Name.Trim();
            if (ticketType.SaleEndsAt <= ticketType.SaleStartsAt)
            {
                errors.Add($"Loại vé \"{name}\": thời gian kết thúc bán phải sau thời gian mở bán.");
            }

            if (ticketType.SaleEndsAt > request.EndsAt)
            {
                errors.Add($"Loại vé \"{name}\": phải ngừng bán trước khi sự kiện kết thúc.");
            }

            if (ticketType.MaxQuantityPerOrder > ticketType.TotalQuantity)
            {
                errors.Add($"Loại vé \"{name}\": số vé tối đa mỗi đơn vượt quá tổng số vé.");
            }
        }

        return errors;
    }

    private Task<bool> CategoryIsActiveAsync(Guid categoryId, CancellationToken cancellationToken) =>
        _dbContext.EventCategories.AnyAsync(
            x => x.Id == categoryId && x.IsActive,
            cancellationToken);

    private Task<bool> HasActiveTicketTypeAsync(Guid eventId, CancellationToken cancellationToken) =>
        _dbContext.TicketTypes.AnyAsync(
            x => x.EventId == eventId && x.IsActive,
            cancellationToken);

    private static Event NewEvent(
        Guid organizationId,
        Guid currentUserId,
        EventDetailsRequest request,
        DateTimeOffset now)
    {
        var evt = new Event
        {
            OrganizationId = organizationId,
            CategoryId = request.CategoryId,
            CreatedByUserId = currentUserId,
            Slug = SlugGenerator.Create(request.Title),
            Status = EventStatus.Draft,
            CreatedAt = now
        };
        ApplyFields(evt, request);
        return evt;
    }

    private static void ApplyFields(Event evt, EventDetailsRequest request)
    {
        evt.Title = request.Title.Trim();
        evt.Description = request.Description.Trim();
        evt.VenueName = request.VenueName.Trim();
        evt.Address = request.Address.Trim();
        evt.City = request.City.Trim();
        evt.CoverImageFileId = request.CoverImageFileId;
        evt.StartsAt = request.StartsAt;
        evt.EndsAt = request.EndsAt;
    }

    private async Task<List<string>> ValidateImagesAsync(
        Guid currentUserId,
        Event? existingEvent,
        EventDetailsRequest request,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var fileIds = new HashSet<Guid>();

        if (request.CoverImageFileId is { } coverId)
        {
            if (coverId == Guid.Empty)
            {
                errors.Add("Mã ảnh bìa không hợp lệ.");
            }
            else
            {
                fileIds.Add(coverId);
            }
        }

        if (request.DetailImages is { Count: > 0 } detailImages)
        {
            var seenDetailIds = new HashSet<Guid>();
            foreach (var item in detailImages)
            {
                if (item.FileId == Guid.Empty)
                {
                    errors.Add("Mã ảnh chi tiết không hợp lệ.");
                    continue;
                }

                if (!seenDetailIds.Add(item.FileId))
                {
                    errors.Add("Danh sách ảnh chi tiết có ảnh bị trùng lặp.");
                    continue;
                }

                fileIds.Add(item.FileId);
            }
        }

        if (fileIds.Count == 0 || errors.Count > 0)
        {
            return errors;
        }

        var storedFiles = await _dbContext.StoredFiles
            .AsNoTracking()
            .Where(x => fileIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var existingAttachedIds = new HashSet<Guid>();
        if (existingEvent is not null)
        {
            if (existingEvent.CoverImageFileId is { } currentCoverId)
            {
                existingAttachedIds.Add(currentCoverId);
            }

            var currentDetailIds = await _dbContext.EventImages
                .AsNoTracking()
                .Where(x => x.EventId == existingEvent.Id)
                .Select(x => x.StoredFileId)
                .ToListAsync(cancellationToken);
            foreach (var id in currentDetailIds)
            {
                existingAttachedIds.Add(id);
            }
        }

        var documentFileIds = (await _dbContext.EventDocuments
                .AsNoTracking()
                .Where(x => fileIds.Contains(x.StoredFileId))
                .Select(x => x.StoredFileId)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        foreach (var fileId in fileIds)
        {
            if (!storedFiles.TryGetValue(fileId, out var file))
            {
                errors.Add("Không tìm thấy tệp ảnh đã tải lên.");
                break;
            }

            if (!file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"Tệp \"{file.OriginalFileName}\" không phải là ảnh hợp lệ.");
                break;
            }

            if (documentFileIds.Contains(fileId))
            {
                errors.Add("Không thể sử dụng tài liệu pháp lý làm ảnh sự kiện.");
                break;
            }

            if (file.UploadedByUserId != currentUserId && !existingAttachedIds.Contains(fileId))
            {
                errors.Add("Bạn không có quyền sử dụng tệp ảnh này.");
                break;
            }
        }

        return errors;
    }

    private void AddEventImages(
        Guid eventId,
        IEnumerable<EventImageItemRequest>? images,
        DateTimeOffset now)
    {
        if (images is null)
        {
            return;
        }

        var order = 0;
        foreach (var item in images)
        {
            _dbContext.EventImages.Add(new EventImage
            {
                EventId = eventId,
                StoredFileId = item.FileId,
                DisplayOrder = order++,
                Caption = item.Caption?.Trim() ?? string.Empty,
                CreatedAt = now
            });
        }
    }

    private void AddHistory(
        Event evt,
        EventStatus fromStatus,
        Guid currentUserId,
        string note,
        DateTimeOffset now) =>
        _dbContext.EventApprovalHistories.Add(new EventApprovalHistory
        {
            EventId = evt.Id,
            FromStatus = fromStatus,
            ToStatus = evt.Status,
            ActionByUserId = currentUserId,
            Note = note,
            CreatedAt = now
        });

    private void AddTicketTypes(Guid eventId, IEnumerable<TicketTypeRequest> ticketTypes)
    {
        foreach (var ticketType in ticketTypes)
        {
            _dbContext.TicketTypes.Add(new TicketType
            {
                EventId = eventId,
                Name = ticketType.Name.Trim(),
                Description = ticketType.Description?.Trim() ?? string.Empty,
                Price = ticketType.Price,
                Currency = "VND",
                TotalQuantity = ticketType.TotalQuantity,
                MaxQuantityPerOrder = ticketType.MaxQuantityPerOrder,
                SaleStartsAt = ticketType.SaleStartsAt,
                SaleEndsAt = ticketType.SaleEndsAt,
                IsActive = true
            });
        }
    }

    private async Task<ManagedEventResponse> LoadManagedAsync(
        Guid eventId,
        CancellationToken cancellationToken) =>
        (await EventReadModel.LoadAsync(
            _dbContext,
            _dbContext.Events.Where(x => x.Id == eventId),
            cancellationToken)).Single();

    private static EventSubmittedNotification ToNotification(
        ManagedEventResponse evt,
        bool isResubmission) =>
        new(
            evt.Id,
            evt.Title,
            evt.OrganizationName,
            evt.CreatedByName,
            evt.CreatedByEmail,
            evt.StartsAt,
            isResubmission);

    private Task<bool> HasPaidOrdersAsync(Guid eventId, CancellationToken cancellationToken) =>
        _dbContext.Orders.AsNoTracking().AnyAsync(
            x => x.EventId == eventId && x.Status == OrderStatus.Paid,
            cancellationToken);

    private static EventSnapshot CaptureSnapshot(Event evt) =>
        new(evt.Title, evt.StartsAt, evt.EndsAt, evt.VenueName, evt.Address, evt.City);

    private static List<string> GetImportantChangedFields(
        EventSnapshot previous,
        EventDetailsRequest request)
    {
        var changed = new List<string>();
        if (!string.Equals(previous.Title, request.Title.Trim(), StringComparison.Ordinal))
            changed.Add(nameof(Event.Title));
        if (previous.StartsAt != request.StartsAt)
            changed.Add(nameof(Event.StartsAt));
        if (previous.EndsAt != request.EndsAt)
            changed.Add(nameof(Event.EndsAt));
        if (!string.Equals(previous.VenueName, request.VenueName.Trim(), StringComparison.Ordinal))
            changed.Add(nameof(Event.VenueName));
        if (!string.Equals(previous.Address, request.Address.Trim(), StringComparison.Ordinal))
            changed.Add(nameof(Event.Address));
        if (!string.Equals(previous.City, request.City.Trim(), StringComparison.Ordinal))
            changed.Add(nameof(Event.City));
        return changed;
    }

    private async Task TryNotifyEventUpdatedAsync(EventUpdatedNotification notification)
    {
        try
        {
            await _changeNotifier.NotifyEventUpdatedAsync(notification, CancellationToken.None);
        }
        catch (Exception)
        {
            // Thông báo thất bại không làm fail thao tác cập nhật đã commit.
        }
    }

    private async Task TryNotifyEventCancelledAsync(EventCancelledNotification notification)
    {
        try
        {
            await _changeNotifier.NotifyEventCancelledAsync(notification, CancellationToken.None);
        }
        catch (Exception)
        {
            // Thông báo thất bại không làm fail thao tác hủy đã commit.
        }
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
