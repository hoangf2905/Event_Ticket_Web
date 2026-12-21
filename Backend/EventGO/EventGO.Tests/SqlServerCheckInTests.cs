using EventGO.Application.Orders;
using EventGO.Application.Payments;
using EventGO.Application.Reservations;
using EventGO.Application.Tickets;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Authorization;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Orders;
using EventGO.Infrastructure.Payments;
using EventGO.Infrastructure.Persistence;
using EventGO.Infrastructure.Reservations;
using EventGO.Infrastructure.Tickets;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// FR44, BR09 trên SQL Server thật: hai cổng quét cùng một vé cùng lúc thì đúng một
/// lượt check-in thành công, lượt kia bị từ chối "đã sử dụng" và ghi bất thường (FR46).
/// </summary>
public sealed class SqlServerCheckInTests
{
    private static string Server()
    {
        var server = Environment.GetEnvironmentVariable("EVENTGO_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server)) Assert.Skip("Set EVENTGO_TEST_SQLSERVER to an isolated SQL Server instance.");
        return server!;
    }

    [Fact]
    public async Task Concurrent_scans_of_one_ticket_check_in_exactly_once()
    {
        await using var database = await SqlServerProcedureTestDatabase.CreateAsync(Server());
        var ticketCode = await IssueOneTicketAsync(database);

        var staffUserId = Guid.NewGuid();
        await using (var context = database.CreateContext())
        {
            var roleId = await context.Roles
                .Where(x => x.NormalizedName == "CHECKINSTAFF")
                .Select(x => x.Id)
                .SingleAsync();
            context.Users.Add(new ApplicationUser
            {
                Id = staffUserId,
                UserName = "gate-staff",
                NormalizedUserName = "GATE-STAFF",
                Email = "gate-staff@example.com",
                NormalizedEmail = "GATE-STAFF@EXAMPLE.COM",
                FullName = "Nhân viên cổng",
                IsActive = true
            });
            context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = staffUserId, RoleId = roleId });
            context.EventStaffAssignments.Add(new EventStaffAssignment
            {
                EventId = database.EventId,
                StaffUserId = staffUserId,
                AssignedByUserId = database.UserId,
                AssignedAt = database.Now
            });
            await context.SaveChangesAsync();
        }

        // Sự kiện bắt đầu lúc Now + 1 ngày: quét lúc bắt đầu, trong khung giờ check-in.
        var clock = new TestTimeProvider(database.Now.AddDays(1));
        var gates = Enumerable.Range(0, 2).Select(_ => database.CreateContext()).ToList();
        try
        {
            var results = await Task.WhenAll(gates.Select((context, index) =>
                CreateTicketService(context, clock).CheckInAsync(
                    staffUserId,
                    database.EventId,
                    new CheckInTicketRequest { TicketCode = ticketCode, GateName = $"Cổng {index + 1}" })));

            Assert.Single(results, x => x.Error == TicketCheckInError.None);
            var refused = Assert.Single(results, x => x.Error == TicketCheckInError.AlreadyCheckedIn);
            Assert.NotNull(refused.Ticket);
        }
        finally
        {
            foreach (var context in gates)
            {
                await context.DisposeAsync();
            }
        }

        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.CheckIns.CountAsync());
        Assert.Equal(TicketStatus.Used, (await verify.Tickets.SingleAsync()).Status);
        var anomaly = await verify.CheckInAnomalies.SingleAsync();
        Assert.Equal(CheckInAnomalyKind.TicketReused, anomaly.Kind);

        var stats = await CreateTicketService(verify, clock)
            .GetCheckInStatsAsync(staffUserId, isPlatformAdmin: false, database.EventId);
        Assert.NotNull(stats);
        Assert.Equal(1, stats.CheckedIn);
        Assert.Equal(1, stats.Sold);
    }

    private static TicketService CreateTicketService(EventGoDbContext context, TimeProvider clock) =>
        new(
            context,
            new OrganizationAuthorizer(context),
            clock,
            Options.Create(new CheckInOptions()),
            NullLogger<TicketService>.Instance);

    /// <summary>Phát hành một vé theo đúng luồng giữ chỗ → đơn hàng → thanh toán.</summary>
    private static async Task<string> IssueOneTicketAsync(SqlServerProcedureTestDatabase database)
    {
        var inventoryId = await database.AddInventoryAsync("Check-in zone", 5);
        await using var context = database.CreateContext();
        var operations = new SqlServerReservationDatabaseOperations(context);
        var clock = new TestTimeProvider(database.Now);

        var reservation = await database.CreateReservationService(context)
            .CreateAsync(database.UserId, "check-in-issuance", new CreateReservationRequest
            {
                EventId = database.EventId,
                Items = [new CreateReservationItemRequest { TicketTypeId = inventoryId, Quantity = 1 }]
            });
        Assert.Equal(ReservationError.None, reservation.Error);

        var order = await new OrderService(context, operations, clock).CreateAsync(
            database.UserId,
            new CreateOrderRequest
            {
                ReservationId = reservation.Reservation!.Id,
                CustomerName = "Khách",
                CustomerEmail = "customer@example.com",
                CustomerPhone = "+84000000000"
            });
        Assert.Equal(OrderError.None, order.Error);

        var payment = new Payment
        {
            OrderId = order.Order!.Id,
            Provider = "verified-test-provider",
            PaymentReference = Guid.NewGuid().ToString("N"),
            Amount = order.Order.TotalAmount,
            Currency = order.Order.Currency,
            Status = PaymentStatus.Pending
        };
        context.Payments.Add(payment);
        await context.SaveChangesAsync();

        var completion = await new PaymentCompletionService(context, operations, clock, TestTicketQr.Tokens)
            .CompleteVerifiedPaymentAsync(payment.Id, "check-in-tx");
        Assert.Equal(PaymentCompletionError.None, completion.Error);

        return await context.Tickets.AsNoTracking().Select(x => x.TicketCode).SingleAsync();
    }
}
