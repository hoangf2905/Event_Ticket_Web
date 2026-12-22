using EventGO.Application.Reservations;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventGO.Tests;

public sealed class SqlServerReservationConcurrencyTests
{
    [Theory]
    [InlineData(1, 1, 8, 1)]
    [InlineData(7, 2, 12, 3)]
    [InlineData(3, 4, 4, 0)]
    public async Task Many_users_never_reserve_more_than_capacity(int capacity, int quantity, int attempts, int expectedWinners)
    {
        await using var database = await SqlServerProcedureTestDatabase.CreateAsync(SqlReservationFixture.Server());
        var typeId = await database.AddInventoryAsync("Contended inventory", capacity);
        var userIds = Enumerable.Range(0, attempts).Select(_ => Guid.NewGuid()).ToArray();
        await using (var seed = database.CreateContext())
        {
            foreach (var id in userIds)
            {
                seed.Users.Add(new ApplicationUser
                {
                    Id = id, UserName = $"user-{id:N}", NormalizedUserName = $"USER-{id:N}",
                    Email = $"{id:N}@example.com", NormalizedEmail = $"{id:N}@EXAMPLE.COM",
                    FullName = "Concurrent Buyer", IsActive = true
                });
            }
            await seed.SaveChangesAsync();
        }
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = userIds.Select(async id =>
        {
            await using var db = database.CreateContext();
            await gate.Task;
            return await database.CreateReservationService(db).CreateAsync(id, "per-user-key",
                new CreateReservationRequest
                {
                    EventId = database.EventId, Items = [new() { TicketTypeId = typeId, Quantity = quantity }]
                });
        }).ToArray();
        gate.SetResult();
        var results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(45));
        Assert.Equal(expectedWinners, results.Count(x => x.Error == ReservationError.None));
        Assert.Equal(attempts - expectedWinners, results.Count(x => x.Error == ReservationError.InventoryInsufficient));
        await using var verify = database.CreateContext();
        var inventory = await verify.TicketTypes.AsNoTracking().SingleAsync();
        Assert.Equal(expectedWinners * quantity, inventory.ReservedQuantity);
        Assert.Equal(0, inventory.SoldQuantity);
        Assert.InRange(inventory.ReservedQuantity, 0, capacity);
        Assert.Equal(expectedWinners, await verify.Reservations.CountAsync());
        Assert.Equal(expectedWinners, await verify.ReservationItems.CountAsync());
    }

    [Fact]
    public async Task Reserve_and_cancel_race_never_leaks_or_double_releases_inventory()
    {
        await using var database = await SqlServerProcedureTestDatabase.CreateAsync(SqlReservationFixture.Server());
        var typeId = await database.AddInventoryAsync("Release race", 2);
        var request = new CreateReservationRequest
        {
            EventId = database.EventId, Items = [new() { TicketTypeId = typeId, Quantity = 2 }]
        };
        await using var setup = database.CreateContext();
        var original = await database.CreateReservationService(setup).CreateAsync(database.UserId, "original", request);
        Assert.Equal(ReservationError.None, original.Error);
        await using var reserveDb = database.CreateContext();
        await using var cancelDb = database.CreateContext();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<ReservationResult> ReserveAsync()
        {
            await gate.Task;
            return await database.CreateReservationService(reserveDb).CreateAsync(database.UserId, "replacement", request);
        }
        async Task<ReservationResult> CancelAsync()
        {
            await gate.Task;
            return await database.CreateReservationService(cancelDb).CancelAsync(original.Reservation!.Id, database.UserId);
        }
        var reserve = ReserveAsync();
        var cancel = CancelAsync();
        gate.SetResult();
        await Task.WhenAll(reserve, cancel).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(ReservationError.None, (await cancel).Error);
        Assert.Equal(ReservationStatus.Cancelled, (await cancel).Reservation!.Status);
        var result = await reserve;
        Assert.Contains(result.Error, new[] { ReservationError.None, ReservationError.InventoryInsufficient });
        await using var verify = database.CreateContext();
        var stock = await verify.TicketTypes.AsNoTracking().SingleAsync();
        Assert.Equal(result.Error == ReservationError.None ? 2 : 0, stock.ReservedQuantity);
        Assert.Equal(0, stock.SoldQuantity);
        if (result.Error == ReservationError.InventoryInsufficient)
        {
            result = await database.CreateReservationService(verify).CreateAsync(database.UserId, "replacement", request);
            Assert.Equal(ReservationError.None, result.Error);
        }
        Assert.Equal(2, await verify.Reservations.CountAsync());
        Assert.Equal(1, await verify.Reservations.CountAsync(x => x.Status == ReservationStatus.Active));
        Assert.Equal(2, await verify.TicketTypes.Select(x => x.ReservedQuantity).SingleAsync());
    }
}
