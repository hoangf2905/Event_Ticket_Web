using EventGO.Application.Authorization;
using EventGO.Application.Tickets;
using EventGO.Application.Tickets.Dtos;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Tickets;

public class TicketService : ITicketService
{
    private readonly EventGoDbContext _dbContext;
    private readonly IOrganizationAuthorizer _authorizer;
    private readonly TimeProvider _timeProvider;
    private readonly CheckInOptions _checkInOptions;
    private readonly ILogger<TicketService> _logger;

    public TicketService(
        EventGoDbContext dbContext,
        IOrganizationAuthorizer authorizer,
        TimeProvider timeProvider,
        IOptions<CheckInOptions> checkInOptions,
        ILogger<TicketService> logger)
    {
        _dbContext = dbContext;
        _authorizer = authorizer;
        _timeProvider = timeProvider;
        _checkInOptions = checkInOptions.Value;
        _logger = logger;
    }

    // ───────────────────────────────────────────────
    //  "Vé của tôi"
    // ───────────────────────────────────────────────

    public async Task<List<TicketResponse>> GetMyTicketsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var tickets = await (
            from ticket in _dbContext.Tickets.AsNoTracking()
            join orderItem in _dbContext.OrderItems.AsNoTracking()
                on ticket.OrderItemId equals orderItem.Id
            join order in _dbContext.Orders.AsNoTracking()
                on orderItem.OrderId equals order.Id
            join evt in _dbContext.Events.AsNoTracking()
                on order.EventId equals evt.Id
            where order.UserId == userId
                && order.Status == OrderStatus.Paid
            orderby ticket.IssuedAt descending
            select new TicketResponse
            {
                Id = ticket.Id,
                TicketCode = ticket.TicketCode,
                EventTitle = evt.Title,
                EventStartsAt = evt.StartsAt,
                VenueName = evt.VenueName,
                TicketTypeName = orderItem.TicketTypeName,
                Status = ticket.Status.ToString(),
                IssuedAt = ticket.IssuedAt,
                QrToken = null // Không trả raw token trong danh sách
            }
        ).ToListAsync(cancellationToken);

        return tickets;
    }

    // ───────────────────────────────────────────────
    //  Xác thực vé + Check-in (UC21, BR09)
    // ───────────────────────────────────────────────

    public async Task<TicketCheckInResult> ValidateTicketAsync(
        Guid staffUserId,
        Guid eventId,
        ValidateTicketRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await AuthorizeScanAsync(staffUserId, eventId, cancellationToken);
        if (access.Rejection is { } rejection)
        {
            return rejection;
        }

        var lookup = await FindTicketAsync(request, cancellationToken);
        return Judge(lookup, eventId) ?? new(lookup!.Ticket, TicketCheckInError.None);
    }

    public async Task<TicketCheckInResult> CheckInAsync(
        Guid staffUserId,
        Guid eventId,
        CheckInTicketRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await AuthorizeScanAsync(staffUserId, eventId, cancellationToken);
        if (access.Rejection is { } rejection)
        {
            // Sơ đồ 4A: quét ngoài giờ bị từ chối và ghi log (UC25).
            if (rejection.Error == TicketCheckInError.OutsideWindow)
            {
                await RecordAnomalyAsync(
                    eventId,
                    staffUserId,
                    await FindTicketAsync(request, cancellationToken),
                    rejection);
            }

            return rejection;
        }

        var lookup = await FindTicketAsync(request, cancellationToken);
        if (Judge(lookup, eventId) is { } refused)
        {
            await RecordAnomalyAsync(eventId, staffUserId, lookup, refused);
            return refused;
        }

        var found = lookup!.Ticket;
        var ticket = await _dbContext.Tickets
            .SingleAsync(x => x.Id == found.TicketId, cancellationToken);

        var now = _timeProvider.GetUtcNow();
        ticket.Status = TicketStatus.Used;
        ticket.UsedAt = now;

        _dbContext.CheckIns.Add(new CheckIn
        {
            TicketId = ticket.Id,
            EventStaffAssignmentId = access.AssignmentId,
            CheckedInAt = now,
            GateName = request.GateName?.Trim(),
            Note = request.Note?.Trim()
        });

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception is DbUpdateConcurrencyException
                || exception.IsUniqueViolation())
        {
            // Hai cổng quét cùng một vé: RowVersion của Ticket hoặc
            // unique index CheckIns.TicketId chặn lượt thứ hai.
            // Lỗi DB khác không bị che, để lộ ra thành 500 và được log.
            _dbContext.ChangeTracker.Clear();
            var winner = await FindTicketAsync(request, cancellationToken);
            var reused = new TicketCheckInResult(winner?.Ticket ?? found, TicketCheckInError.AlreadyCheckedIn);
            await RecordAnomalyAsync(eventId, staffUserId, winner ?? lookup, reused);
            return reused;
        }

        // NFR14: tra được một lượt check-in từ log (kèm CorrelationId của request).
        _logger.LogInformation(
            "Check-in vé {TicketId} tại sự kiện {EventId} bởi nhân viên {StaffUserId}, phân công {AssignmentId}, cổng {GateName}",
            ticket.Id,
            eventId,
            staffUserId,
            access.AssignmentId,
            request.GateName?.Trim());

        found.Status = ticket.Status.ToString();
        found.IsCheckedIn = true;
        found.CheckedInAt = now;
        return new(found, TicketCheckInError.None);
    }

    public async Task<CheckInStatsResponse?> GetCheckInStatsAsync(
        Guid userId,
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        // FR47: cho nhân viên được phân công và Ban tổ chức của sự kiện.
        if (await _authorizer.GetActiveStaffAssignmentIdAsync(eventId, userId, cancellationToken) is null)
        {
            var membership = await _authorizer.GetMembershipForEventAsync(eventId, userId, cancellationToken);
            if (membership is null || !OrganizationPermissions.CanManageEvents(membership.Role))
            {
                return null;
            }
        }

        var ticketsOfEvent =
            from ticket in _dbContext.Tickets.AsNoTracking()
            join orderItem in _dbContext.OrderItems.AsNoTracking()
                on ticket.OrderItemId equals orderItem.Id
            join order in _dbContext.Orders.AsNoTracking()
                on orderItem.OrderId equals order.Id
            where order.EventId == eventId
            select new { ticket.Id, ticket.Status, OrderStatus = order.Status };

        // Đã bán: vé của đơn đã thanh toán, chưa bị hủy (đơn hoàn tiền/hủy không tính).
        var sold = await ticketsOfEvent
            .CountAsync(
                x => x.OrderStatus == OrderStatus.Paid && x.Status != TicketStatus.Cancelled,
                cancellationToken);
        var checkedIn = await (
            from checkIn in _dbContext.CheckIns.AsNoTracking()
            join ticket in ticketsOfEvent on checkIn.TicketId equals ticket.Id
            select checkIn.Id).CountAsync(cancellationToken);

        return new CheckInStatsResponse(eventId, checkedIn, sold);
    }

    private sealed record ScanAccess(TicketCheckInResult? Rejection, Guid AssignmentId);

    /// <summary>Phân công còn hiệu lực (UC21 ngoại lệ 6) và trong khung giờ check-in (ngoại lệ 5).</summary>
    private async Task<ScanAccess> AuthorizeScanAsync(
        Guid staffUserId,
        Guid eventId,
        CancellationToken cancellationToken)
    {
        var assignmentId = await _authorizer.GetActiveStaffAssignmentIdAsync(
            eventId,
            staffUserId,
            cancellationToken);

        if (assignmentId is null)
        {
            return new(new(null, TicketCheckInError.Forbidden), Guid.Empty);
        }

        var times = await _dbContext.Events
            .AsNoTracking()
            .Where(x => x.Id == eventId)
            .Select(x => new { x.StartsAt, x.EndsAt })
            .SingleAsync(cancellationToken);

        var window = _checkInOptions.WindowFor(times.StartsAt, times.EndsAt);
        var now = _timeProvider.GetUtcNow();
        if (now < window.OpensAt || now >= window.ClosesAt)
        {
            return new(new(null, TicketCheckInError.OutsideWindow, Window: window), Guid.Empty);
        }

        return new(null, assignmentId.Value);
    }

    /// <summary>Lý do từ chối theo thứ tự UC21: giả, sai sự kiện, đã dùng, không dùng được.</summary>
    private static TicketCheckInResult? Judge(TicketLookup? lookup, Guid eventId)
    {
        if (lookup is null)
        {
            return new(null, TicketCheckInError.TicketNotFound);
        }

        if (lookup.Ticket.EventId != eventId)
        {
            // Không trả thông tin khách của sự kiện khác.
            return new(null, TicketCheckInError.WrongEvent);
        }

        if (lookup.Ticket.IsCheckedIn || lookup.Ticket.Status == TicketStatus.Used.ToString())
        {
            return new(lookup.Ticket, TicketCheckInError.AlreadyCheckedIn);
        }

        return lookup.NotUsableReason is { } reason
            ? new(lookup.Ticket, TicketCheckInError.TicketNotValid, reason)
            : null;
    }

    /// <summary>FR46, BR09: ghi log cảnh báo và lưu lượt quét bất thường cho UC25.</summary>
    private async Task RecordAnomalyAsync(
        Guid eventId,
        Guid staffUserId,
        TicketLookup? lookup,
        TicketCheckInResult refused)
    {
        var kind = refused.Error switch
        {
            TicketCheckInError.TicketNotFound => CheckInAnomalyKind.UnknownTicket,
            TicketCheckInError.WrongEvent => CheckInAnomalyKind.WrongEvent,
            TicketCheckInError.AlreadyCheckedIn => CheckInAnomalyKind.TicketReused,
            TicketCheckInError.TicketNotValid => CheckInAnomalyKind.TicketNotUsable,
            TicketCheckInError.OutsideWindow => CheckInAnomalyKind.OutsideWindow,
            _ => (CheckInAnomalyKind?)null
        };
        if (kind is null)
        {
            return;
        }

        var ticketId = lookup?.Ticket.TicketId;
        _logger.LogWarning(
            "Check-in bất thường {Kind} tại sự kiện {EventId}: vé {TicketId}, nhân viên {StaffUserId}, lý do {Reason}",
            kind,
            eventId,
            ticketId,
            staffUserId,
            refused.Reason);

        _dbContext.CheckInAnomalies.Add(new CheckInAnomaly
        {
            EventId = eventId,
            TicketId = ticketId,
            StaffUserId = staffUserId,
            Kind = kind.Value,
            Detail = refused.Reason,
            OccurredAt = _timeProvider.GetUtcNow()
        });

        // Lượt quét đã xảy ra: vẫn lưu dù client ngắt kết nối giữa chừng.
        await _dbContext.SaveChangesAsync(CancellationToken.None);
    }

    /// <param name="NotUsableReason">
    /// Null khi vé còn hiệu lực, đơn hàng đã thanh toán (chưa hoàn tiền/hủy)
    /// và sự kiện chưa bị hủy; ngược lại là mã trong <see cref="TicketNotUsableReasons"/>.
    /// </param>
    private sealed record TicketLookup(
        TicketValidationResponse Ticket,
        string? NotUsableReason);

    private async Task<TicketLookup?> FindTicketAsync(
        ValidateTicketRequest request,
        CancellationToken cancellationToken)
    {
        var tickets = _dbContext.Tickets.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(request.QrToken))
        {
            var hash = TicketQrTokens.Hash(request.QrToken.Trim());
            tickets = tickets.Where(x => x.QrTokenHash == hash);
        }
        else if (!string.IsNullOrWhiteSpace(request.TicketCode))
        {
            // Mã in trên vé: chữ hoa, nhân viên có thể gõ thường hoặc thừa khoảng trắng.
            var code = request.TicketCode.Trim().ToUpperInvariant();
            tickets = tickets.Where(x => x.TicketCode == code);
        }
        else
        {
            return null;
        }

        var result = await (
            from ticket in tickets
            join orderItem in _dbContext.OrderItems.AsNoTracking()
                on ticket.OrderItemId equals orderItem.Id
            join order in _dbContext.Orders.AsNoTracking()
                on orderItem.OrderId equals order.Id
            join evt in _dbContext.Events.AsNoTracking()
                on order.EventId equals evt.Id
            select new
            {
                ticket.Id,
                ticket.TicketCode,
                ticket.Status,
                OrderStatus = order.Status,
                EventStatus = evt.Status,
                EventId = evt.Id,
                evt.Title,
                orderItem.TicketTypeName,
                order.CustomerName,
                order.CustomerEmail
            }
        ).SingleOrDefaultAsync(cancellationToken);

        if (result is null)
        {
            return null;
        }

        var checkedInAt = await _dbContext.CheckIns
            .AsNoTracking()
            .Where(c => c.TicketId == result.Id)
            .Select(c => (DateTimeOffset?)c.CheckedInAt)
            .SingleOrDefaultAsync(cancellationToken);

        var reason = result switch
        {
            { Status: TicketStatus.Cancelled } => TicketNotUsableReasons.TicketCancelled,
            { OrderStatus: OrderStatus.Refunded } => TicketNotUsableReasons.OrderRefunded,
            { OrderStatus: OrderStatus.Cancelled } => TicketNotUsableReasons.OrderCancelled,
            { OrderStatus: not OrderStatus.Paid } => TicketNotUsableReasons.OrderNotPaid,
            { EventStatus: EventStatus.Cancelled } => TicketNotUsableReasons.EventCancelled,
            _ => null
        };

        var response = new TicketValidationResponse
        {
            TicketId = result.Id,
            TicketCode = result.TicketCode,
            EventId = result.EventId,
            EventTitle = result.Title,
            TicketTypeName = result.TicketTypeName,
            Status = result.Status.ToString(),
            IsCheckedIn = checkedInAt is not null,
            CheckedInAt = checkedInAt,
            CustomerName = result.CustomerName,
            // Người soát vé chỉ cần đối chiếu, không cần email đầy đủ.
            CustomerEmail = MaskEmail(result.CustomerEmail)
        };

        return new TicketLookup(response, reason);
    }

    private static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0)
        {
            return string.Empty;
        }

        var visible = Math.Min(2, at);
        return string.Concat(email.AsSpan(0, visible), "***", email.AsSpan(at));
    }
}
