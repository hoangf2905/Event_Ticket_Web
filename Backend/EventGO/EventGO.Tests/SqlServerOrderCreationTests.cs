using EventGO.Application.Orders;
using EventGO.Application.Reservations;
using EventGO.Infrastructure.Orders;
using EventGO.Infrastructure.Reservations;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventGO.Tests;

public sealed class SqlServerOrderCreationTests
{
    [Fact]
    public async Task Concurrent_create_for_same_hold_creates_one_order_without_reserving_again()
    {
        var connection = Environment.GetEnvironmentVariable("EVENTGO_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(connection)) Assert.Skip("Requires isolated SQL Server test instance.");
        await using var database = await SqlServerProcedureTestDatabase.CreateAsync(connection);
        var typeId = await database.AddInventoryAsync("Order race", 5);
        await using var setup = database.CreateContext();
        var hold = await database.CreateReservationService(setup).CreateAsync(database.UserId,
            "order-race", new CreateReservationRequest
            {
                EventId = database.EventId,
                Items = [new() { TicketTypeId = typeId, Quantity = 2 }]
            });
        Assert.Equal(ReservationError.None, hold.Error);
        var request = new CreateOrderRequest
        {
            ReservationId = hold.Reservation!.Id, CustomerName = "Buyer",
            CustomerEmail = "buyer@example.com", CustomerPhone = "0901234567"
        };
        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<OrderResult> CreateAsync(EventGO.Infrastructure.Persistence.EventGoDbContext db)
        {
            await gate.Task;
            return await new OrderService(db, new SqlServerReservationDatabaseOperations(db),
                new TestTimeProvider(database.Now)).CreateAsync(database.UserId, request);
        }
        var attempts = new[] { CreateAsync(first), CreateAsync(second) };
        gate.SetResult();
        var results = await Task.WhenAll(attempts).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Single(results, x => x.Error == OrderError.None);
        Assert.Single(results, x => x.Error == OrderError.AlreadyCreated);
        await using var verify = database.CreateContext();
        var order = Assert.Single(await verify.Orders.AsNoTracking().ToListAsync());
        Assert.Equal(1000000m, order.TotalAmount);
        var item = Assert.Single(await verify.OrderItems.AsNoTracking().ToListAsync());
        Assert.Equal(2, item.Quantity);
        Assert.Equal(500000m, item.UnitPrice);
        var inventory = await verify.TicketTypes.AsNoTracking().SingleAsync();
        Assert.Equal(2, inventory.ReservedQuantity);
        Assert.Equal(0, inventory.SoldQuantity);
    }
}
