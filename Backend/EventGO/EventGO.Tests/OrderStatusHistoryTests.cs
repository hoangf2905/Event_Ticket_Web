using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// FR61: mỗi lần đơn được tạo hoặc đổi trạng thái qua EF Core, một dòng lịch sử
/// được ghi tự động trong cùng lần lưu, không cần code nghiệp vụ tự ghi.
/// </summary>
public sealed class OrderStatusHistoryTests : IAsyncLifetime
{
    private readonly AuthApiFactory _factory = new();

    public async ValueTask InitializeAsync()
    {
        await _factory.InitializeDatabaseAsync();
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        // Đơn test không cần sự kiện, giữ chỗ hay tài khoản thật.
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Creating_order_records_initial_status_at_created_at()
    {
        var order = await AddOrderAsync();

        var history = await HistoryAsync(order.Id);
        var row = Assert.Single(history);
        Assert.Null(row.FromStatus);
        Assert.Equal(OrderStatus.PendingPayment, row.ToStatus);
        // SQLite trong test lưu thời gian tới mili giây.
        Assert.Equal(order.CreatedAt, row.ChangedAt, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Paying_order_records_transition_at_paid_at()
    {
        var order = await AddOrderAsync();
        var paidAt = order.CreatedAt.AddMinutes(3);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            var tracked = await db.Orders.SingleAsync(x => x.Id == order.Id);
            tracked.Status = OrderStatus.Paid;
            tracked.PaidAt = paidAt;
            await db.SaveChangesAsync();
        }

        var history = await HistoryAsync(order.Id);
        Assert.Equal(2, history.Count);
        Assert.Equal(OrderStatus.PendingPayment, history[1].FromStatus);
        Assert.Equal(OrderStatus.Paid, history[1].ToStatus);
        Assert.Equal(paidAt, history[1].ChangedAt, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Saving_without_status_change_records_nothing()
    {
        var order = await AddOrderAsync();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            var tracked = await db.Orders.SingleAsync(x => x.Id == order.Id);
            tracked.CustomerPhone = "0911111111";
            await db.SaveChangesAsync();
        }

        Assert.Single(await HistoryAsync(order.Id));
    }

    [Fact]
    public async Task Retrying_failed_save_does_not_duplicate_history()
    {
        var order = await AddOrderAsync();
        var other = await AddOrderAsync();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            var tracked = await db.Orders.SingleAsync(x => x.Id == order.Id);
            tracked.Status = OrderStatus.Paid;
            tracked.PaidAt = tracked.CreatedAt.AddMinutes(1);

            // Lần lưu đầu hỏng thật ở CSDL: mã đơn trùng với đơn khác.
            var duplicate = NewOrder();
            duplicate.OrderCode = other.OrderCode;
            db.Orders.Add(duplicate);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

            db.Entry(duplicate).State = EntityState.Detached;
            foreach (var entry in db.ChangeTracker.Entries<OrderStatusHistory>()
                .Where(x => x.Entity.OrderId == duplicate.Id).ToList())
            {
                entry.State = EntityState.Detached;
            }

            await db.SaveChangesAsync();
        }

        var history = await HistoryAsync(order.Id);
        Assert.Equal(2, history.Count);
        Assert.Single(history, x => x.ToStatus == OrderStatus.Paid);
    }

    private static Order NewOrder()
    {
        var createdAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        return new Order
        {
            OrderCode = $"EGO-{Guid.NewGuid():N}",
            UserId = Guid.NewGuid(),
            EventId = Guid.NewGuid(),
            ReservationId = Guid.NewGuid(),
            CustomerName = "Trần Thị Khách",
            CustomerEmail = "khach@example.com",
            CustomerPhone = "0900000000",
            TotalAmount = 100_000m,
            Status = OrderStatus.PendingPayment,
            CreatedAt = createdAt,
            ExpiresAt = createdAt.AddMinutes(15),
            RowVersion = [1]
        };
    }

    private async Task<Order> AddOrderAsync()
    {
        var order = NewOrder();
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order;
    }

    private async Task<List<OrderStatusHistory>> HistoryAsync(Guid orderId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var rows = await db.OrderStatusHistories.AsNoTracking()
            .Where(x => x.OrderId == orderId)
            .ToListAsync();
        return rows.OrderBy(x => x.ChangedAt).ThenBy(x => x.FromStatus.HasValue).ToList();
    }
}
