using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

public sealed class OrdersApiTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private static readonly Guid MusicCategoryId = Guid.Parse("0d6f2a1e-6c1b-4b1e-9a51-1f0a8d6e3b01");

    private readonly AuthApiFactory _factory = new();
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _client = _factory.CreateClient();
        await _factory.InitializeDatabaseAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Order_query_endpoints_require_authentication()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/orders/mine")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync($"/api/orders/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task User_can_only_view_own_orders_with_items_and_latest_payment()
    {
        var (_, ownerId) = await CreateAndLoginUserAsync("owner");
        var (aliceToken, aliceId) = await CreateAndLoginUserAsync("alice");
        var (bobToken, bobId) = await CreateAndLoginUserAsync("bob");

        var seeded = await SeedOrdersAsync(ownerId, aliceId, bobId);

        // Alice lấy danh sách đơn hàng của mình (chỉ có 2 đơn, mới nhất lên đầu).
        var mineResponse = await SendAsync(HttpMethod.Get, "/api/orders/mine", aliceToken);
        Assert.Equal(HttpStatusCode.OK, mineResponse.StatusCode);
        using (var doc = JsonDocument.Parse(await mineResponse.Content.ReadAsStringAsync()))
        {
            var items = doc.RootElement;
            Assert.Equal(2, items.GetArrayLength());

            var first = items[0];
            Assert.Equal(seeded.AliceOrder2Id, first.GetProperty("id").GetGuid());
            Assert.Equal("PendingPayment", first.GetProperty("status").GetString());
            Assert.Equal("Đêm nhạc mùa đông", first.GetProperty("eventTitle").GetString());
            Assert.Equal(1, first.GetProperty("items").GetArrayLength());
            Assert.Equal(JsonValueKind.Null, first.GetProperty("latestPayment").ValueKind);

            var second = items[1];
            Assert.Equal(seeded.AliceOrder1Id, second.GetProperty("id").GetGuid());
            Assert.Equal("Paid", second.GetProperty("status").GetString());
            Assert.Equal(1000000m, second.GetProperty("totalAmount").GetDecimal());
            var latestPayment = second.GetProperty("latestPayment");
            Assert.Equal("Succeeded", latestPayment.GetProperty("status").GetString());
            Assert.Equal("PAY-LATEST", latestPayment.GetProperty("paymentReference").GetString());
        }

        // Alice xem chi tiết đơn của chính mình -> 200 OK.
        var ownDetail = await SendAsync(HttpMethod.Get, $"/api/orders/{seeded.AliceOrder1Id}", aliceToken);
        Assert.Equal(HttpStatusCode.OK, ownDetail.StatusCode);
        using (var doc = JsonDocument.Parse(await ownDetail.Content.ReadAsStringAsync()))
        {
            Assert.Equal(seeded.AliceOrder1Id, doc.RootElement.GetProperty("id").GetGuid());
            Assert.Equal("VIP", doc.RootElement.GetProperty("items")[0].GetProperty("ticketTypeName").GetString());
            Assert.Equal(2, doc.RootElement.GetProperty("items")[0].GetProperty("quantity").GetInt32());
        }

        // Bob không xem được đơn của Alice -> 404 NotFound.
        var bobAttempt = await SendAsync(HttpMethod.Get, $"/api/orders/{seeded.AliceOrder1Id}", bobToken);
        Assert.Equal(HttpStatusCode.NotFound, bobAttempt.StatusCode);

        // Order ID không tồn tại -> 404 NotFound.
        var missing = await SendAsync(HttpMethod.Get, $"/api/orders/{Guid.NewGuid()}", aliceToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private async Task<(string Token, Guid UserId)> CreateAndLoginUserAsync(string prefix)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@eventgo.test";
        var register = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = prefix,
            email,
            password = ValidPassword,
            confirmPassword = ValidPassword
        });
        register.EnsureSuccessStatusCode();

        var login = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            email,
            password = ValidPassword
        });
        login.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        return (
            doc.RootElement.GetProperty("accessToken").GetString()!,
            doc.RootElement.GetProperty("user").GetProperty("id").GetGuid());
    }

    private async Task<(Guid AliceOrder1Id, Guid AliceOrder2Id)> SeedOrdersAsync(
        Guid ownerId,
        Guid aliceId,
        Guid bobId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();

        var now = DateTimeOffset.UtcNow;
        var org = new Organization { Name = "Test Org", IsActive = true };
        db.Organizations.Add(org);
        db.OrganizationMembers.Add(new OrganizationMember
        {
            OrganizationId = org.Id,
            UserId = ownerId,
            Role = OrganizationMemberRole.Owner,
            IsActive = true
        });

        var evt = new Event
        {
            OrganizationId = org.Id,
            CategoryId = MusicCategoryId,
            CreatedByUserId = ownerId,
            Title = "Đêm nhạc mùa đông",
            Slug = $"evt-{Guid.NewGuid():N}",
            Description = "Mô tả",
            VenueName = "Nhà hát Lớn",
            Address = "1 Tràng Tiền",
            City = "Hà Nội",
            StartsAt = now.AddDays(5),
            EndsAt = now.AddDays(5).AddHours(3),
            Status = EventStatus.Published,
            PublishedAt = now,
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        db.Events.Add(evt);

        var ticketType = new TicketType
        {
            EventId = evt.Id,
            Name = "VIP",
            Description = "Ghế VIP",
            Price = 500000m,
            Currency = "VND",
            TotalQuantity = 50,
            SoldQuantity = 2,
            MaxQuantityPerOrder = 4,
            SaleStartsAt = now.AddDays(-1),
            SaleEndsAt = now.AddDays(4),
            IsActive = true,
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        db.TicketTypes.Add(ticketType);

        var res1 = new Reservation
        {
            EventId = evt.Id,
            UserId = aliceId,
            IdempotencyKey = $"idem-{Guid.NewGuid():N}",
            Status = ReservationStatus.Converted,
            CreatedAt = now.AddHours(-2),
            ExpiresAt = now.AddHours(-1),
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        var res2 = new Reservation
        {
            EventId = evt.Id,
            UserId = aliceId,
            IdempotencyKey = $"idem-{Guid.NewGuid():N}",
            Status = ReservationStatus.Active,
            CreatedAt = now.AddMinutes(-5),
            ExpiresAt = now.AddMinutes(10),
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        var resBob = new Reservation
        {
            EventId = evt.Id,
            UserId = bobId,
            IdempotencyKey = $"idem-{Guid.NewGuid():N}",
            Status = ReservationStatus.Active,
            CreatedAt = now.AddMinutes(-3),
            ExpiresAt = now.AddMinutes(12),
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        db.Reservations.AddRange(res1, res2, resBob);

        var aliceOrder1 = new Order
        {
            OrderCode = $"EGO-{Guid.NewGuid():N}",
            UserId = aliceId,
            EventId = evt.Id,
            ReservationId = res1.Id,
            CustomerName = "Alice",
            CustomerEmail = "alice@eventgo.test",
            CustomerPhone = "0901234567",
            TotalAmount = 1000000m,
            Currency = "VND",
            Status = OrderStatus.Paid,
            CreatedAt = now.AddHours(-2),
            ExpiresAt = now.AddHours(-1),
            PaidAt = now.AddHours(-2).AddMinutes(2),
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        var aliceOrder2 = new Order
        {
            OrderCode = $"EGO-{Guid.NewGuid():N}",
            UserId = aliceId,
            EventId = evt.Id,
            ReservationId = res2.Id,
            CustomerName = "Alice",
            CustomerEmail = "alice@eventgo.test",
            CustomerPhone = "0901234567",
            TotalAmount = 500000m,
            Currency = "VND",
            Status = OrderStatus.PendingPayment,
            CreatedAt = now.AddMinutes(-5),
            ExpiresAt = now.AddMinutes(10),
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        var bobOrder = new Order
        {
            OrderCode = $"EGO-{Guid.NewGuid():N}",
            UserId = bobId,
            EventId = evt.Id,
            ReservationId = resBob.Id,
            CustomerName = "Bob",
            CustomerEmail = "bob@eventgo.test",
            CustomerPhone = "0909876543",
            TotalAmount = 500000m,
            Currency = "VND",
            Status = OrderStatus.PendingPayment,
            CreatedAt = now.AddMinutes(-3),
            ExpiresAt = now.AddMinutes(12),
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        db.Orders.AddRange(aliceOrder1, aliceOrder2, bobOrder);

        db.OrderItems.AddRange(
            new OrderItem { OrderId = aliceOrder1.Id, TicketTypeId = ticketType.Id, TicketTypeName = "VIP", UnitPrice = 500000m, Quantity = 2 },
            new OrderItem { OrderId = aliceOrder2.Id, TicketTypeId = ticketType.Id, TicketTypeName = "VIP", UnitPrice = 500000m, Quantity = 1 },
            new OrderItem { OrderId = bobOrder.Id, TicketTypeId = ticketType.Id, TicketTypeName = "VIP", UnitPrice = 500000m, Quantity = 1 });

        db.Payments.AddRange(
            new Payment
            {
                OrderId = aliceOrder1.Id,
                Provider = "VNPAY",
                PaymentReference = "PAY-OLD",
                Amount = 1000000m,
                Currency = "VND",
                Status = PaymentStatus.Failed,
                CreatedAt = now.AddHours(-2).AddMinutes(1),
                FailureReason = "Timeout",
                RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
            },
            new Payment
            {
                OrderId = aliceOrder1.Id,
                Provider = "VNPAY",
                PaymentReference = "PAY-LATEST",
                Amount = 1000000m,
                Currency = "VND",
                Status = PaymentStatus.Succeeded,
                CreatedAt = now.AddHours(-2).AddMinutes(2),
                PaidAt = now.AddHours(-2).AddMinutes(2),
                RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
            });

        await db.SaveChangesAsync();
        return (aliceOrder1.Id, aliceOrder2.Id);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string token)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }
}
