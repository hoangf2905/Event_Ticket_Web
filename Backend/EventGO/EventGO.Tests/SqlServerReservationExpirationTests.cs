using EventGO.Application.Orders;
using EventGO.Application.Payments;
using EventGO.Application.Reservations;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Orders;
using EventGO.Infrastructure.Payments;
using EventGO.Infrastructure.Persistence;
using EventGO.Infrastructure.Reservations;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventGO.Tests;

public sealed class SqlServerReservationExpirationTests
{
    [Fact]
    public async Task Paid_conversion_is_never_released_by_later_sweeps()
    {
        await using var database = await SqlServerProcedureTestDatabase.CreateAsync(SqlReservationFixture.Server());
        var payable = await SqlReservationFixture.PayableAsync(database);
        var clock = new TestTimeProvider(database.Now);
        await using var paymentDb = database.CreateContext();
        var result = await SqlReservationFixture.Completion(paymentDb, clock)
            .CompleteVerifiedPaymentAsync(payable.PaymentId, "paid-before-expiry");
        Assert.Equal(PaymentCompletionError.None, result.Error);
        clock.Advance(TimeSpan.FromMinutes(6));
        await using var expiryDb = database.CreateContext();
        var expiry = SqlReservationFixture.Reservations(expiryDb, clock);
        Assert.Equal(0, await expiry.ExpireDueAsync());
        Assert.Equal(0, await expiry.ExpireDueAsync());
        await SqlReservationFixture.AssertFinalAsync(database, payable, paid: true);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Simultaneous_expiry_and_payment_obey_the_exact_boundary(int millisecondsFromExpiry)
    {
        await using var database = await SqlServerProcedureTestDatabase.CreateAsync(SqlReservationFixture.Server());
        var payable = await SqlReservationFixture.PayableAsync(database);
        var clock = new TestTimeProvider(payable.ExpiresAt.AddMilliseconds(millisecondsFromExpiry));
        await using var paymentDb = database.CreateContext();
        await using var expiryDb = database.CreateContext();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<PaymentCompletionResult> PayAsync()
        {
            await gate.Task;
            return await SqlReservationFixture.Completion(paymentDb, clock)
                .CompleteVerifiedPaymentAsync(payable.PaymentId, "expiry-boundary");
        }
        async Task<int> ExpireAsync()
        {
            await gate.Task;
            return await SqlReservationFixture.Reservations(expiryDb, clock).ExpireDueAsync();
        }
        var pay = PayAsync();
        var expire = ExpireAsync();
        gate.SetResult();
        await Task.WhenAll(pay, expire).WaitAsync(TimeSpan.FromSeconds(30));
        if (millisecondsFromExpiry < 0)
        {
            Assert.Equal(PaymentCompletionError.None, (await pay).Error);
            Assert.Equal(0, await expire);
        }
        else
        {
            Assert.Contains((await pay).Error, new[]
            {
                PaymentCompletionError.LatePaymentPolicyUndefined,
                PaymentCompletionError.ReservationNotActive
            });
            Assert.Equal(1, await expire);
        }
        await SqlReservationFixture.AssertFinalAsync(database, payable, paid: millisecondsFromExpiry < 0);
        Assert.Equal(0, await SqlReservationFixture.Reservations(expiryDb, clock).ExpireDueAsync());
    }

    [Fact]
    public async Task Conversion_and_expiry_contend_after_payment_passes_precheck_before_deadline()
    {
        await using var database = await SqlServerProcedureTestDatabase.CreateAsync(SqlReservationFixture.Server());
        var payable = await SqlReservationFixture.PayableAsync(database);
        var clock = new TestTimeProvider(payable.ExpiresAt.AddMilliseconds(-1));
        await using var paymentDb = database.CreateContext();
        await using var expiryDb = database.CreateContext();
        await using var blocker = database.CreateContext();
        await using var rowLock = await blocker.Database.BeginTransactionAsync();
        // U locks still allow precheck reads, but block either procedure's U lock.
        await blocker.Database.ExecuteSqlInterpolatedAsync($"SELECT Id FROM dbo.Reservations WITH (UPDLOCK, HOLDLOCK, ROWLOCK) WHERE Id = {payable.ReservationId}");
        var paymentOperations = new ObservedOperations(new SqlServerReservationDatabaseOperations(paymentDb));
        var expiryOperations = new ObservedOperations(new SqlServerReservationDatabaseOperations(expiryDb));
        var paymentService = new PaymentCompletionService(paymentDb, paymentOperations, clock, TestTicketQr.Tokens);
        var expiryService = new ReservationService(expiryDb, expiryOperations, clock,
            Microsoft.Extensions.Options.Options.Create(new ReservationOptions()));
        Task<PaymentCompletionResult> payment;
        Task<int> expiration;
        try
        {
            payment = paymentService.CompleteVerifiedPaymentAsync(payable.PaymentId, "waiting-at-expiry");
            await paymentOperations.ConversionStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            clock.Advance(TimeSpan.FromMilliseconds(2));
            expiration = expiryService.ExpireDueAsync();
            await expiryOperations.ExpirationStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(payment.IsCompleted);
            Assert.False(expiration.IsCompleted);
        }
        finally { await rowLock.RollbackAsync(); }
        await Task.WhenAll(payment, expiration).WaitAsync(TimeSpan.FromSeconds(30));
        var outcome = await payment;
        Assert.Contains(outcome.Error, new[]
        {
            PaymentCompletionError.None, PaymentCompletionError.LatePaymentPolicyUndefined,
            PaymentCompletionError.ReservationNotActive
        });
        var paid = outcome.Error == PaymentCompletionError.None;
        Assert.Equal(paid ? 0 : 1, await expiration);
        await SqlReservationFixture.AssertFinalAsync(database, payable, paid);
        // This proves atomicity for either winner; it does not choose a policy
        // for money arriving late or a pre-deadline callback waiting on a lock.
    }

    private sealed class ObservedOperations(IReservationDatabaseOperations inner) : IReservationDatabaseOperations
    {
        public TaskCompletionSource ConversionStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ExpirationStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<ReservationTransitionResult> ConvertReservationAsync(Guid id, DateTimeOffset now, CancellationToken ct = default)
        {
            var operation = inner.ConvertReservationAsync(id, now, ct);
            ConversionStarted.TrySetResult();
            return await operation;
        }
        public async Task<ReservationTransitionResult> ExpireReservationAsync(Guid id, DateTimeOffset now, CancellationToken ct = default)
        {
            var operation = inner.ExpireReservationAsync(id, now, ct);
            ExpirationStarted.TrySetResult();
            return await operation;
        }
        public Task<InventoryReservationResult> ReserveInventoryAsync(Guid id, int quantity, CancellationToken ct = default) => inner.ReserveInventoryAsync(id, quantity, ct);
        public Task<ReservationTransitionResult> CancelReservationAsync(Guid id, DateTimeOffset now, CancellationToken ct = default) => inner.CancelReservationAsync(id, now, ct);
        public Task<bool> LockActiveReservationForOrderAsync(Guid id, DateTimeOffset now, CancellationToken ct = default) => inner.LockActiveReservationForOrderAsync(id, now, ct);
    }
}

internal sealed record SqlPayable(Guid TypeId, Guid ReservationId, Guid OrderId, Guid PaymentId,
    string OrderCode, string PaymentReference, DateTimeOffset ExpiresAt);

internal static class SqlReservationFixture
{
    public static string Server()
    {
        var server = Environment.GetEnvironmentVariable("EVENTGO_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server)) Assert.Skip("Requires isolated SQL Server test instance.");
        return server!;
    }

    public static ReservationService Reservations(EventGoDbContext db, TimeProvider clock) => new(db,
        new SqlServerReservationDatabaseOperations(db), clock,
        Microsoft.Extensions.Options.Options.Create(new ReservationOptions { Duration = TimeSpan.FromMinutes(5) }));

    public static PaymentCompletionService Completion(EventGoDbContext db, TimeProvider clock) => new(db,
        new SqlServerReservationDatabaseOperations(db), clock, TestTicketQr.Tokens);

    public static async Task<SqlPayable> PayableAsync(SqlServerProcedureTestDatabase database)
    {
        var typeId = await database.AddInventoryAsync("Payable", 5);
        await using var db = database.CreateContext();
        var hold = await database.CreateReservationService(db).CreateAsync(database.UserId,
            Guid.NewGuid().ToString("N"), new CreateReservationRequest
            {
                EventId = database.EventId, Items = [new() { TicketTypeId = typeId, Quantity = 2 }]
            });
        Assert.Equal(ReservationError.None, hold.Error);
        var order = await new OrderService(db, new SqlServerReservationDatabaseOperations(db),
            new TestTimeProvider(database.Now)).CreateAsync(database.UserId, new CreateOrderRequest
            {
                ReservationId = hold.Reservation!.Id, CustomerName = "Buyer",
                CustomerEmail = "buyer@example.com", CustomerPhone = "0901234567"
            });
        Assert.Equal(OrderError.None, order.Error);
        var entity = await db.Orders.SingleAsync(x => x.Id == order.Order!.Id);
        var payment = new Payment
        {
            OrderId = entity.Id, Provider = "PaymentGate", PaymentReference = $"PG-{Guid.NewGuid():N}",
            Amount = entity.TotalAmount, Currency = entity.Currency, CreatedAt = database.Now
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync();
        return new(typeId, hold.Reservation!.Id, entity.Id, payment.Id,
            entity.OrderCode, payment.PaymentReference, hold.Reservation.ExpiresAt);
    }

    public static async Task AssertFinalAsync(SqlServerProcedureTestDatabase database, SqlPayable payable, bool paid)
    {
        await using var verify = database.CreateContext();
        var stock = await verify.TicketTypes.AsNoTracking().SingleAsync(x => x.Id == payable.TypeId);
        Assert.Equal(0, stock.ReservedQuantity);
        Assert.Equal(paid ? 2 : 0, stock.SoldQuantity);
        Assert.Equal(paid ? ReservationStatus.Converted : ReservationStatus.Expired,
            await verify.Reservations.Where(x => x.Id == payable.ReservationId).Select(x => x.Status).SingleAsync());
        var order = await verify.Orders.AsNoTracking().SingleAsync(x => x.Id == payable.OrderId);
        var payment = await verify.Payments.AsNoTracking().SingleAsync(x => x.Id == payable.PaymentId);
        Assert.Equal(paid ? OrderStatus.Paid : OrderStatus.PendingPayment, order.Status);
        Assert.Equal(paid ? PaymentStatus.Succeeded : PaymentStatus.Pending, payment.Status);
        var tickets = await verify.Tickets.AsNoTracking().ToListAsync();
        Assert.Equal(paid ? 2 : 0, tickets.Count);
        if (paid) ReservationFlowTests.AssertIssuedTicketsAreWellFormed(tickets);
    }
}
