using EventGO.Application.Orders;
using EventGO.Application.Reservations;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Infrastructure.Orders;

public sealed class OrderService : IOrderService
{
    private readonly EventGoDbContext _dbContext;
    private readonly IReservationDatabaseOperations _databaseOperations;
    private readonly TimeProvider _timeProvider;

    public OrderService(
        EventGoDbContext dbContext,
        IReservationDatabaseOperations databaseOperations,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _databaseOperations = databaseOperations;
        _timeProvider = timeProvider;
    }

    public async Task<OrderResult> CreateAsync(
        Guid userId,
        CreateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var reservation = await _dbContext.Reservations
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Id == request.ReservationId && x.UserId == userId,
                cancellationToken);

        if (reservation is null)
        {
            return new(OrderError.ReservationNotFound);
        }

        if (reservation.Status != ReservationStatus.Active)
        {
            return new(OrderError.ReservationNotActive);
        }

        var now = _timeProvider.GetUtcNow();
        if (reservation.ExpiresAt <= now)
        {
            return new(OrderError.ReservationExpired);
        }

        if (await _dbContext.Orders.AsNoTracking()
            .AnyAsync(x => x.ReservationId == reservation.Id, cancellationToken))
        {
            return new(OrderError.AlreadyCreated);
        }

        // UC07 ngoại lệ 5, BR01: chỉ sự kiện Đã xuất bản mới tạo đơn được. Giữ chỗ
        // tạo lúc còn mở bán không được dùng để mua khi sự kiện đã tạm dừng/ẩn/hủy
        // hoặc đang chờ duyệt lại; giữ chỗ sẽ tự hết hạn và nhả vé (UC28).
        var eventStatus = await _dbContext.Events.AsNoTracking()
            .Where(x => x.Id == reservation.EventId)
            .Select(x => x.Status)
            .SingleAsync(cancellationToken);
        if (eventStatus != EventStatus.Published)
        {
            return new(OrderError.EventNotSaleable);
        }

        var reservationItems = await _dbContext.ReservationItems
            .AsNoTracking()
            .Where(x => x.ReservationId == reservation.Id)
            .ToListAsync(cancellationToken);
        var ticketTypeIds = reservationItems.Select(x => x.TicketTypeId).ToArray();
        var ticketTypes = await _dbContext.TicketTypes
            .AsNoTracking()
            .Where(x => ticketTypeIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var currencies = ticketTypes.Values
            .Select(x => x.Currency)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (currencies.Length != 1 || ticketTypes.Count != reservationItems.Count)
        {
            return new(OrderError.CurrencyMismatch);
        }

        await using var transaction =
            await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var locked = await _databaseOperations.LockActiveReservationForOrderAsync(
            reservation.Id,
            now,
            cancellationToken);
        if (!locked)
        {
            await transaction.RollbackAsync(cancellationToken);
            var current = await _dbContext.Reservations
                .AsNoTracking()
                .SingleAsync(x => x.Id == reservation.Id, cancellationToken);

            return new(current.ExpiresAt <= now
                ? OrderError.ReservationExpired
                : OrderError.ReservationNotActive);
        }

        var order = new Order
        {
            ReservationId = reservation.Id,
            EventId = reservation.EventId,
            UserId = userId,
            OrderCode = $"EGO-{Guid.NewGuid():N}",
            CustomerName = request.CustomerName.Trim(),
            CustomerEmail = request.CustomerEmail.Trim(),
            CustomerPhone = request.CustomerPhone.Trim(),
            Currency = currencies[0],
            TotalAmount = reservationItems.Sum(x => x.UnitPriceSnapshot * x.Quantity),
            Status = OrderStatus.PendingPayment,
            CreatedAt = now,
            ExpiresAt = reservation.ExpiresAt
        };

        var orderItems = reservationItems.Select(item => new OrderItem
        {
            OrderId = order.Id,
            TicketTypeId = item.TicketTypeId,
            TicketTypeName = ticketTypes[item.TicketTypeId].Name,
            UnitPrice = item.UnitPriceSnapshot,
            Quantity = item.Quantity
        }).ToArray();

        _dbContext.Orders.Add(order);
        _dbContext.OrderItems.AddRange(orderItems);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            _dbContext.ChangeTracker.Clear();

            if (await _dbContext.Orders.AsNoTracking()
                .AnyAsync(x => x.ReservationId == reservation.Id, cancellationToken))
            {
                return new(OrderError.AlreadyCreated);
            }

            return new(OrderError.ConcurrencyConflict);
        }

        return new(OrderError.None, Map(order, orderItems));
    }

    public Task<List<OrderSummaryResponse>> GetMineAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        LoadSummariesAsync(
            _dbContext.Orders.AsNoTracking().Where(x => x.UserId == userId),
            cancellationToken);

    public async Task<OrderSummaryResponse?> GetByIdAsync(
        Guid userId,
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var items = await LoadSummariesAsync(
            _dbContext.Orders.AsNoTracking()
                .Where(x => x.Id == orderId && x.UserId == userId),
            cancellationToken);
        return items.Count > 0 ? items[0] : null;
    }

    private async Task<List<OrderSummaryResponse>> LoadSummariesAsync(
        IQueryable<Order> ordersQuery,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from order in ordersQuery
            join evt in _dbContext.Events.AsNoTracking()
                on order.EventId equals evt.Id
            orderby order.CreatedAt descending
            select new
            {
                Order = order,
                EventTitle = evt.Title,
                EventCoverImageFileId = evt.CoverImageFileId,
                EventStartsAt = evt.StartsAt,
                VenueName = evt.VenueName,
                City = evt.City
            }
        ).ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return new();
        }

        var orderIds = rows.Select(x => x.Order.Id).ToList();

        var itemsByOrder = (await _dbContext.OrderItems
                .AsNoTracking()
                .Where(x => orderIds.Contains(x.OrderId))
                .ToListAsync(cancellationToken))
            .GroupBy(x => x.OrderId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<OrderItemResponse>)g
                    .OrderBy(x => x.TicketTypeName)
                    .Select(x => new OrderItemResponse(
                        x.Id,
                        x.TicketTypeId,
                        x.TicketTypeName,
                        x.UnitPrice,
                        x.Quantity))
                    .ToArray());

        var latestPaymentByOrder = (await _dbContext.Payments
                .AsNoTracking()
                .Where(x => orderIds.Contains(x.OrderId))
                .ToListAsync(cancellationToken))
            .GroupBy(x => x.OrderId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(p => p.CreatedAt)
                    .ThenByDescending(p => p.PaidAt)
                    .First());

        return rows
            .Select(row =>
            {
                itemsByOrder.TryGetValue(row.Order.Id, out var items);
                latestPaymentByOrder.TryGetValue(row.Order.Id, out var payment);

                return new OrderSummaryResponse(
                    row.Order.Id,
                    row.Order.OrderCode,
                    row.Order.ReservationId,
                    row.Order.EventId,
                    row.EventTitle,
                    row.EventCoverImageFileId is { } coverId
                        ? $"/api/files/{coverId}"
                        : null,
                    row.EventStartsAt,
                    row.VenueName,
                    row.City,
                    row.Order.CustomerName,
                    row.Order.CustomerEmail,
                    row.Order.CustomerPhone,
                    row.Order.Status.ToString(),
                    row.Order.TotalAmount,
                    row.Order.Currency,
                    row.Order.CreatedAt,
                    row.Order.ExpiresAt,
                    row.Order.PaidAt,
                    items ?? Array.Empty<OrderItemResponse>(),
                    payment is null
                        ? null
                        : new OrderPaymentSummaryResponse(
                            payment.Id,
                            payment.Provider,
                            payment.PaymentReference,
                            payment.Amount,
                            payment.Currency,
                            payment.Status.ToString(),
                            payment.CreatedAt,
                            payment.PaidAt,
                            payment.FailureReason));
            })
            .ToList();
    }

    private static OrderResponse Map(Order order, IEnumerable<OrderItem> items) =>
        new(
            order.Id,
            order.ReservationId,
            order.EventId,
            order.Status,
            order.TotalAmount,
            order.Currency,
            order.ExpiresAt,
            items.Select(x => new OrderItemResponse(
                x.Id,
                x.TicketTypeId,
                x.TicketTypeName,
                x.UnitPrice,
                x.Quantity)).ToArray());
}
