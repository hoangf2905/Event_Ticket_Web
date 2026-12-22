using EventGO.Application.Orders;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Infrastructure.Orders;

/// <summary>
/// Tra cứu đơn hàng toàn hệ thống cho Admin (FR61, UC24 bước 1–4). Chỉ đọc.
/// Đơn chờ thanh toán đã quá hạn được báo là Expired: CSDL không đổi trạng thái
/// đơn khi hết hạn, chỉ worker nhả vé giữ chỗ.
/// </summary>
public sealed class AdminOrderQueryService : IAdminOrderQueryService
{
    private readonly EventGoDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public AdminOrderQueryService(EventGoDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<(List<AdminOrderSummaryResponse> Items, int TotalCount)> SearchAsync(
        AdminOrderQuery query,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        var orders = Filter(_dbContext.Orders.AsNoTracking(), query, now);

        var rows =
            from order in orders
            join evt in _dbContext.Events.AsNoTracking() on order.EventId equals evt.Id into events
            from evt in events.DefaultIfEmpty()
            select new
            {
                Order = order,
                EventTitle = evt == null ? string.Empty : evt.Title,
                TicketCount = _dbContext.OrderItems
                    .Where(x => x.OrderId == order.Id)
                    .Sum(x => (int?)x.Quantity) ?? 0,
                LatestPayment = _dbContext.Payments
                    .Where(x => x.OrderId == order.Id)
                    .OrderByDescending(x => x.CreatedAt)
                    .ThenByDescending(x => x.Id)
                    .Select(x => new { x.Provider, x.Status })
                    .FirstOrDefault()
            };

        if (!string.IsNullOrWhiteSpace(query.EventTitle))
        {
            var title = query.EventTitle.Trim().ToLower();
            rows = rows.Where(x => x.EventTitle.ToLower().Contains(title));
        }

        var totalCount = await rows.CountAsync(cancellationToken);

        // Sắp phụ theo Id để các đơn cùng thời điểm có thứ tự cố định,
        // phân trang không lặp hay sót đơn.
        var page = await rows
            .OrderByDescending(x => x.Order.CreatedAt)
            .ThenByDescending(x => x.Order.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        var items = page.Select(x => new AdminOrderSummaryResponse(
                x.Order.Id,
                x.Order.OrderCode,
                x.Order.UserId,
                x.Order.CustomerName,
                x.Order.CustomerEmail,
                x.Order.EventId,
                x.EventTitle,
                EffectiveStatus(x.Order, now).ToString(),
                x.Order.TotalAmount,
                x.Order.Currency,
                x.TicketCount,
                x.LatestPayment?.Provider,
                x.LatestPayment?.Status.ToString(),
                x.Order.CreatedAt,
                x.Order.ExpiresAt,
                x.Order.PaidAt))
            .ToList();

        return (items, totalCount);
    }

    public async Task<AdminOrderDetailResponse?> GetAsync(
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await _dbContext.Orders.AsNoTracking()
            .Include(x => x.Items)
            .SingleOrDefaultAsync(x => x.Id == orderId, cancellationToken);
        if (order is null)
        {
            return null;
        }

        var evt = await _dbContext.Events.AsNoTracking()
            .Where(x => x.Id == order.EventId)
            .Select(x => new AdminOrderEventResponse(
                x.Id,
                x.Title,
                x.StartsAt,
                x.VenueName,
                x.City,
                x.OrganizationId,
                _dbContext.Organizations
                    .Where(o => o.Id == x.OrganizationId)
                    .Select(o => o.Name)
                    .FirstOrDefault() ?? string.Empty))
            .SingleOrDefaultAsync(cancellationToken)
            ?? new AdminOrderEventResponse(
                order.EventId, string.Empty, default, string.Empty, string.Empty, Guid.Empty, string.Empty);

        var accountEmail = await _dbContext.Users.AsNoTracking()
            .Where(x => x.Id == order.UserId)
            .Select(x => x.Email)
            .FirstOrDefaultAsync(cancellationToken);

        var payments = (await _dbContext.Payments.AsNoTracking()
                .Where(x => x.OrderId == order.Id)
                .ToListAsync(cancellationToken))
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => new AdminOrderPaymentResponse(
                x.Id,
                x.Provider,
                x.PaymentReference,
                x.ProviderTransactionId,
                x.Amount,
                x.Currency,
                x.Status.ToString(),
                x.CreatedAt,
                x.PaidAt,
                x.FailureReason))
            .ToList();

        var tickets = (await (
                    from ticket in _dbContext.Tickets.AsNoTracking()
                    join item in _dbContext.OrderItems.AsNoTracking() on ticket.OrderItemId equals item.Id
                    where item.OrderId == order.Id
                    select new { Ticket = ticket, item.TicketTypeName })
                .ToListAsync(cancellationToken))
            .OrderBy(x => x.Ticket.IssuedAt)
            .ThenBy(x => x.Ticket.TicketCode, StringComparer.Ordinal)
            .Select(x => new AdminOrderTicketResponse(
                x.Ticket.Id,
                x.Ticket.TicketCode,
                x.TicketTypeName,
                x.Ticket.Status.ToString(),
                x.Ticket.IssuedAt,
                x.Ticket.UsedAt))
            .ToList();

        // Dòng tạo đơn (FromStatus null) luôn đứng đầu, kể cả khi cùng thời điểm.
        var history = (await _dbContext.OrderStatusHistories.AsNoTracking()
                .Where(x => x.OrderId == order.Id)
                .ToListAsync(cancellationToken))
            .OrderBy(x => x.ChangedAt)
            .ThenBy(x => x.FromStatus.HasValue)
            .Select(x => new AdminOrderStatusChangeResponse(
                x.FromStatus?.ToString(),
                x.ToStatus.ToString(),
                x.ChangedAt))
            .ToList();

        var now = _timeProvider.GetUtcNow();
        return new AdminOrderDetailResponse(
            order.Id,
            order.OrderCode,
            order.UserId,
            accountEmail,
            order.CustomerName,
            order.CustomerEmail,
            order.CustomerPhone,
            EffectiveStatus(order, now).ToString(),
            order.TotalAmount,
            order.Currency,
            order.CreatedAt,
            order.ExpiresAt,
            order.PaidAt,
            evt,
            order.Items
                .Select(x => new OrderItemResponse(x.Id, x.TicketTypeId, x.TicketTypeName, x.UnitPrice, x.Quantity))
                .ToList(),
            payments,
            tickets,
            history);
    }

    private static IQueryable<Order> Filter(IQueryable<Order> orders, AdminOrderQuery query, DateTimeOffset now)
    {
        if (!string.IsNullOrWhiteSpace(query.OrderCode))
        {
            var code = query.OrderCode.Trim().ToLower();
            orders = orders.Where(x => x.OrderCode.ToLower().Contains(code));
        }

        if (!string.IsNullOrWhiteSpace(query.Email))
        {
            var email = query.Email.Trim().ToLower();
            orders = orders.Where(x => x.CustomerEmail.ToLower().Contains(email));
        }

        if (query.EventId is { } eventId)
        {
            orders = orders.Where(x => x.EventId == eventId);
        }

        orders = query.Status switch
        {
            null => orders,
            OrderStatus.PendingPayment => orders.Where(x =>
                x.Status == OrderStatus.PendingPayment && x.ExpiresAt > now),
            OrderStatus.Expired => orders.Where(x =>
                x.Status == OrderStatus.Expired
                || (x.Status == OrderStatus.PendingPayment && x.ExpiresAt <= now)),
            var status => orders.Where(x => x.Status == status)
        };

        if (query.From is { } from)
        {
            orders = orders.Where(x => x.CreatedAt >= from);
        }

        if (query.To is { } to)
        {
            orders = orders.Where(x => x.CreatedAt <= to);
        }

        return orders;
    }

    private static OrderStatus EffectiveStatus(Order order, DateTimeOffset now) =>
        order.Status == OrderStatus.PendingPayment && order.ExpiresAt <= now
            ? OrderStatus.Expired
            : order.Status;
}
