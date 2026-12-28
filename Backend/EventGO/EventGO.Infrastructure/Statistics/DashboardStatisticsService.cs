using EventGO.Application.Statistics;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Payments;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Statistics;

public sealed class DashboardStatisticsService : IDashboardStatisticsService
{
    private const string DefaultCurrency = "VND";
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    private readonly EventGoDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly PaymentGateOptions _paymentGate;

    public DashboardStatisticsService(
        EventGoDbContext dbContext,
        TimeProvider timeProvider,
        IOptions<PaymentGateOptions> paymentGate)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _paymentGate = paymentGate.Value;
    }

    public async Task<AdminDashboardStatsResponse> GetAdminDashboardAsync(
        CancellationToken cancellationToken = default)
    {
        var vnNow = _timeProvider.GetUtcNow().ToOffset(VietnamOffset);
        var startOfMonthUtc = new DateTimeOffset(
            vnNow.Year, vnNow.Month, 1, 0, 0, 0, VietnamOffset).ToUniversalTime();

        var totalUsers = await _dbContext.Users.AsNoTracking()
            .CountAsync(cancellationToken);
        var activeUsers = await _dbContext.Users.AsNoTracking()
            .CountAsync(u => u.IsActive, cancellationToken);
        var newUsersThisMonth = await _dbContext.Users.AsNoTracking()
            .CountAsync(u => u.CreatedAt >= startOfMonthUtc, cancellationToken);

        var pendingEventsCount = await _dbContext.Events.AsNoTracking()
            .CountAsync(e => e.Status == EventStatus.PendingApproval, cancellationToken);
        var publishedEventsCount = await _dbContext.Events.AsNoTracking()
            .CountAsync(e => e.Status == EventStatus.Published, cancellationToken);

        var paidOrdersQuery = _dbContext.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Paid && o.Currency == DefaultCurrency);

        var paidOrdersCount = await paidOrdersQuery.CountAsync(cancellationToken);
        var (totalTransactionAmount, transactionAmountThisMonth) =
            await SumPaidOrderAmountsAsync(paidOrdersQuery, startOfMonthUtc, cancellationToken);

        var totalActiveTickets = await _dbContext.Tickets.AsNoTracking()
            .CountAsync(t => t.Status != TicketStatus.Cancelled, cancellationToken);
        var checkedInTickets = await _dbContext.Tickets.AsNoTracking()
            .CountAsync(t => t.Status == TicketStatus.Used, cancellationToken);
        var checkInCount = await _dbContext.CheckIns.AsNoTracking()
            .CountAsync(cancellationToken);
        var checkInAnomalyCount = await _dbContext.CheckInAnomalies.AsNoTracking()
            .CountAsync(cancellationToken);

        var paymentGateConfigured = !string.IsNullOrWhiteSpace(_paymentGate.BaseUrl)
            && !string.IsNullOrWhiteSpace(_paymentGate.Secret);

        return new AdminDashboardStatsResponse(
            totalTransactionAmount,
            transactionAmountThisMonth,
            DefaultCurrency,
            paidOrdersCount,
            totalUsers,
            newUsersThisMonth,
            activeUsers,
            pendingEventsCount,
            publishedEventsCount,
            totalActiveTickets,
            checkedInTickets,
            checkInCount,
            checkInAnomalyCount,
            paymentGateConfigured);
    }

    public async Task<OrganizerDashboardStatsResponse> GetOrganizerDashboardAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default)
    {
        // Cùng phạm vi phân quyền với EventQueryService.GetManagedAsync.
        var organizationIds = await (
            from member in _dbContext.OrganizationMembers.AsNoTracking()
            join organization in _dbContext.Organizations.AsNoTracking()
                on member.OrganizationId equals organization.Id
            where member.UserId == currentUserId
                && member.IsActive
                && organization.IsActive
                && (member.Role == OrganizationMemberRole.Owner
                    || member.Role == OrganizationMemberRole.Manager)
            select member.OrganizationId
        ).ToListAsync(cancellationToken);

        if (organizationIds.Count == 0)
        {
            return new OrganizerDashboardStatsResponse(0, 0, 0, 0, 0, 0m, DefaultCurrency);
        }

        var eventIdsQuery = _dbContext.Events.AsNoTracking()
            .Where(e => organizationIds.Contains(e.OrganizationId));

        var totalEventsCount = await eventIdsQuery.CountAsync(cancellationToken);
        var publishedEventsCount = await eventIdsQuery
            .CountAsync(e => e.Status == EventStatus.Published, cancellationToken);

        var managedEventIds = await eventIdsQuery
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);

        if (managedEventIds.Count == 0)
        {
            return new OrganizerDashboardStatsResponse(
                totalEventsCount, publishedEventsCount, 0, 0, 0, 0m, DefaultCurrency);
        }

        var paidOrdersQuery = _dbContext.Orders.AsNoTracking()
            .Where(o => managedEventIds.Contains(o.EventId)
                && o.Status == OrderStatus.Paid
                && o.Currency == DefaultCurrency);

        var paidOrdersCount = await paidOrdersQuery.CountAsync(cancellationToken);
        var (totalRevenue, _) =
            await SumPaidOrderAmountsAsync(paidOrdersQuery, null, cancellationToken);

        var ticketsQuery =
            from ticket in _dbContext.Tickets.AsNoTracking()
            join item in _dbContext.OrderItems.AsNoTracking() on ticket.OrderItemId equals item.Id
            join order in _dbContext.Orders.AsNoTracking() on item.OrderId equals order.Id
            where managedEventIds.Contains(order.EventId)
                && order.Status == OrderStatus.Paid
                && ticket.Status != TicketStatus.Cancelled
            select ticket.Status;

        var soldTicketsCount = await ticketsQuery.CountAsync(cancellationToken);
        var checkedInTicketsCount = await ticketsQuery
            .CountAsync(status => status == TicketStatus.Used, cancellationToken);

        return new OrganizerDashboardStatsResponse(
            totalEventsCount,
            publishedEventsCount,
            soldTicketsCount,
            checkedInTicketsCount,
            paidOrdersCount,
            totalRevenue,
            DefaultCurrency);
    }

    private async Task<(decimal Total, decimal ThisMonth)> SumPaidOrderAmountsAsync(
        IQueryable<EventGO.Domain.Entities.Order> paidOrdersQuery,
        DateTimeOffset? startOfMonthUtc,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.IsSqlServer())
        {
            var total = await paidOrdersQuery
                .SumAsync(o => (decimal?)o.TotalAmount, cancellationToken) ?? 0m;
            var thisMonth = startOfMonthUtc.HasValue
                ? await paidOrdersQuery
                    .Where(o => (o.PaidAt ?? o.CreatedAt) >= startOfMonthUtc.Value)
                    .SumAsync(o => (decimal?)o.TotalAmount, cancellationToken) ?? 0m
                : 0m;
            return (total, thisMonth);
        }

        // SQLite không hỗ trợ SUM trên cột decimal trong EF Core: cộng chính xác bằng decimal ở bộ nhớ.
        var rows = await paidOrdersQuery
            .Select(o => new { o.TotalAmount, Timestamp = o.PaidAt ?? o.CreatedAt })
            .ToListAsync(cancellationToken);

        var sumTotal = rows.Sum(x => x.TotalAmount);
        var sumMonth = startOfMonthUtc.HasValue
            ? rows.Where(x => x.Timestamp >= startOfMonthUtc.Value).Sum(x => x.TotalAmount)
            : 0m;
        return (sumTotal, sumMonth);
    }
}
