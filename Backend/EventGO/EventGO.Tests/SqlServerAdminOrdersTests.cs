using System.Net;
using EventGO.Application.Authentication;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// FR61 trên SQL Server: tìm không phân biệt hoa thường (cả tiếng Việt), lọc đơn hết
/// hạn, lần thanh toán gần nhất và lịch sử trạng thái dịch đúng sang T-SQL.
/// </summary>
public sealed class SqlServerAdminOrdersTests
{
    private static string Server()
    {
        var server = Environment.GetEnvironmentVariable("EVENTGO_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server)) Assert.Skip("Set EVENTGO_TEST_SQLSERVER to an isolated SQL Server instance.");
        return server!;
    }

    [Fact]
    public async Task Search_and_detail_work_on_sql_server()
    {
        await using var database = await SqlServerProcedureTestDatabase.CreateAsync(Server());
        await using var context = database.CreateContext();
        await using var factory = new AuthApiFactory(context.Database.GetConnectionString()!);
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        // Đơn test không cần giữ chỗ, hạng vé hay tài khoản mua thật.
        await context.Database.ExecuteSqlRawAsync(
            "EXEC sp_MSforeachtable 'ALTER TABLE ? NOCHECK CONSTRAINT ALL'");

        var kit = new CheckInTestKit(factory, client);
        var admin = await kit.CreateAccountAsync("sql-admin", SystemRoles.PlatformAdmin);
        var organizer = await kit.CreateOrganizerAsync();
        var eventId = await kit.SeedEventAsync(
            organizer.OrganizationId, organizer.OwnerId, title: "Diễn đàn Khởi Nghiệp");

        var now = DateTimeOffset.UtcNow;
        var paid = NewOrder(eventId, now.AddMinutes(-30), now.AddMinutes(-15));
        var lapsed = NewOrder(eventId, now.AddHours(-2), now.AddHours(-1));
        context.Orders.AddRange(paid, lapsed);
        await context.SaveChangesAsync();
        context.Payments.Add(new Payment
        {
            OrderId = paid.Id, Provider = "VietQR", PaymentReference = "PAY-1", Amount = paid.TotalAmount,
            Status = PaymentStatus.Failed, CreatedAt = now.AddMinutes(-29)
        });
        context.Payments.Add(new Payment
        {
            OrderId = paid.Id, Provider = "VietQR", PaymentReference = "PAY-2", Amount = paid.TotalAmount,
            Status = PaymentStatus.Succeeded, CreatedAt = now.AddMinutes(-28), PaidAt = now.AddMinutes(-27)
        });
        paid.Status = OrderStatus.Paid;
        paid.PaidAt = now.AddMinutes(-27);
        await context.SaveChangesAsync();

        var byCode = await kit.SendAsync(
            HttpMethod.Get,
            $"/api/admin/orders?orderCode={paid.OrderCode[4..14].ToUpperInvariant()}&eventTitle={Uri.EscapeDataString("KHỞI NGHIỆP")}",
            admin.Token);
        Assert.Equal(HttpStatusCode.OK, byCode.StatusCode);
        var row = Assert.Single((await CheckInTestKit.ReadJsonAsync(byCode)).EnumerateArray());
        Assert.Equal(paid.Id, row.GetProperty("id").GetGuid());
        Assert.Equal("Succeeded", row.GetProperty("latestPaymentStatus").GetString());
        Assert.Equal(2, row.GetProperty("ticketCount").GetInt32());

        var expired = await kit.SendAsync(HttpMethod.Get, "/api/admin/orders?status=Expired", admin.Token);
        var expiredRow = Assert.Single((await CheckInTestKit.ReadJsonAsync(expired)).EnumerateArray());
        Assert.Equal(lapsed.Id, expiredRow.GetProperty("id").GetGuid());
        Assert.Equal("1", expired.Headers.GetValues("X-Total-Count").Single());

        var detail = await CheckInTestKit.ReadJsonAsync(
            await kit.SendAsync(HttpMethod.Get, $"/api/admin/orders/{paid.Id}", admin.Token));
        Assert.Equal("Check-in Org", detail.GetProperty("event").GetProperty("organizationName").GetString());
        Assert.Equal(2, detail.GetProperty("payments").GetArrayLength());
        var history = detail.GetProperty("statusHistory").EnumerateArray().ToList();
        Assert.Equal(["PendingPayment", "Paid"], history.Select(x => x.GetProperty("toStatus").GetString()));
        Assert.False(context.Database.HasPendingModelChanges());
    }

    private static Order NewOrder(Guid eventId, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        var order = new Order
        {
            OrderCode = $"EGO-{Guid.NewGuid():N}",
            UserId = Guid.NewGuid(),
            EventId = eventId,
            ReservationId = Guid.NewGuid(),
            CustomerName = "Khách SQL",
            CustomerEmail = "sql@example.com",
            CustomerPhone = "0900000000",
            TotalAmount = 200_000m,
            CreatedAt = createdAt,
            ExpiresAt = expiresAt
        };
        order.Items.Add(new OrderItem
        {
            OrderId = order.Id, TicketTypeId = Guid.NewGuid(), TicketTypeName = "Standard",
            UnitPrice = 100_000m, Quantity = 2
        });
        return order;
    }
}
