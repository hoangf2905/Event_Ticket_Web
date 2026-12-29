using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Application.Events;
using EventGO.Application.Reservations;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EventGO.Tests;

public sealed class SePayWebhookApiTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private const string TestApiKey = "sepay_test_secret_key_2026";
    private const string TestAccountNumber = "0353910608";

    private readonly AuthApiFactory _baseFactory = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("SePay:ApiKey", TestApiKey);
            builder.UseSetting("SePay:AccountNumber", TestAccountNumber);
            builder.UseSetting("SePay:BankId", "MB");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEventApprovalNotifier>();
                services.AddSingleton<IEventApprovalNotifier>(new CapturingEventApprovalNotifier());
                services.RemoveAll<IReservationDatabaseOperations>();
                services.AddScoped<IReservationDatabaseOperations, TestReservationDatabaseOperations>();
            });
        });

        _client = _factory.CreateClient();
        await _baseFactory.InitializeDatabaseAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _baseFactory.DisposeAsync();
    }

    [Fact]
    public async Task Rejects_missing_or_wrong_api_key()
    {
        var payload = MakePayload(id: 1, content: "test", amount: 100_000m);

        using var missing = await SendWebhookAsync(payload, authHeader: null);
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);

        using var wrong = await SendWebhookAsync(payload, authHeader: "Apikey wrong_key");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        using var badScheme = await SendWebhookAsync(payload, authHeader: $"Bearer {TestApiKey}");
        Assert.Equal(HttpStatusCode.Unauthorized, badScheme.StatusCode);
    }

    [Fact]
    public async Task Test_webhook_without_order_code_returns_200_success()
    {
        using var resp = await SendWebhookAsync(
            MakePayload(id: 99, content: "SePay gui thu webhook", amount: 10_000m),
            authHeader: $"Apikey {TestApiKey}");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task Ignores_outgoing_transfer_and_wrong_account_number()
    {
        var (_, orderId, orderCode) = await SeedPendingOrderAsync(amount: 200_000m);

        using var outResp = await SendWebhookAsync(
            MakePayload(id: 2, content: orderCode, amount: 200_000m, transferType: "out"),
            authHeader: $"Apikey {TestApiKey}");
        Assert.Equal(HttpStatusCode.OK, outResp.StatusCode);

        using var wrongAccResp = await SendWebhookAsync(
            MakePayload(id: 3, content: orderCode, amount: 200_000m, accountNumber: "9999999999"),
            authHeader: $"Apikey {TestApiKey}");
        Assert.Equal(HttpStatusCode.OK, wrongAccResp.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(OrderStatus.PendingPayment, (await db.Orders.SingleAsync(x => x.Id == orderId)).Status);
        Assert.Equal(0, await db.Tickets.CountAsync());
    }

    [Fact]
    public async Task Underpaid_transfer_does_not_complete_order()
    {
        var (_, orderId, orderCode) = await SeedPendingOrderAsync(amount: 300_000m);

        using var resp = await SendWebhookAsync(
            MakePayload(id: 4, content: $"Thanh toan {orderCode}", amount: 150_000m),
            authHeader: $"Apikey {TestApiKey}");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(OrderStatus.PendingPayment, (await db.Orders.SingleAsync(x => x.Id == orderId)).Status);
        Assert.Equal(0, await db.Tickets.CountAsync());
    }

    [Fact]
    public async Task Valid_incoming_transfer_with_stripped_hyphen_completes_order_once_and_is_idempotent()
    {
        var (_, orderId, orderCode) = await SeedPendingOrderAsync(amount: 400_000m, quantity: 2);
        // Mô phỏng MB Bank bỏ dấu '-' trong nội dung chuyển khoản.
        var strippedCode = orderCode.Replace("-", string.Empty).ToUpperInvariant();
        var payload = MakePayload(
            id: 92704,
            content: $"NGUYEN VAN A chuyen tien {strippedCode} mua ve",
            amount: 400_000m,
            referenceCode: "MBVCB.20261229.123456");

        using var first = await SendWebhookAsync(payload, authHeader: $"Apikey {TestApiKey}");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True((await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("success").GetBoolean());

        // Bắn trùng webhook lần 2 -> vẫn 200, không phát hành thêm vé.
        using var second = await SendWebhookAsync(payload, authHeader: $"Apikey {TestApiKey}");
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.True((await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("success").GetBoolean());

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var order = await db.Orders.SingleAsync(x => x.Id == orderId);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(2, await db.Tickets.CountAsync());

        var payment = await db.Payments.SingleAsync(x => x.OrderId == orderId);
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal("SEPAY-92704-MBVCB.20261229.123456", payment.ProviderTransactionId);
    }

    private async Task<HttpResponseMessage> SendWebhookAsync(object payload, string? authHeader)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/payments/webhooks/sepay")
        {
            Content = JsonContent.Create(payload)
        };
        if (authHeader is not null)
        {
            req.Headers.TryAddWithoutValidation("Authorization", authHeader);
        }

        return await _client.SendAsync(req);
    }

    private static object MakePayload(
        long id,
        string content,
        decimal amount,
        string transferType = "in",
        string accountNumber = TestAccountNumber,
        string? referenceCode = null) => new
        {
            id,
            gateway = "MBBank",
            transactionDate = "2026-12-29 11:30:00",
            accountNumber,
            subAccount = "",
            code = (string?)null,
            content,
            transferType,
            transferAmount = amount,
            accumulated = 5_000_000m,
            referenceCode = referenceCode ?? $"REF.{id}",
            description = content
        };

    private async Task<(Guid UserId, Guid OrderId, string OrderCode)> SeedPendingOrderAsync(
        decimal amount,
        int quantity = 1)
    {
        var buyer = await _baseFactory.CreateUserAsync($"buyer-{Guid.NewGuid():N}@example.com", ValidPassword);
        var now = DateTimeOffset.UtcNow;

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();

        var category = new EventCategory { Name = "Âm nhạc", Slug = $"nhac-{Guid.NewGuid():N}" };
        var org = new Organization { Name = "Org Test", ContactEmail = "org@ex.com", ContactPhone = "0900000001", Address = "HN", IsActive = true };
        db.EventCategories.Add(category);
        db.Organizations.Add(org);

        var evt = new Event
        {
            OrganizationId = org.Id,
            CategoryId = category.Id,
            CreatedByUserId = buyer.Id,
            Title = "Concert",
            Slug = $"evt-{Guid.NewGuid():N}",
            Description = "Desc",
            VenueName = "Venue",
            Address = "Addr",
            City = "Hà Nội",
            StartsAt = now.AddDays(3),
            EndsAt = now.AddDays(4),
            Status = EventStatus.Published,
            CreatedAt = now
        };
        db.Events.Add(evt);

        var unitPrice = amount / quantity;
        var ticketType = new TicketType
        {
            EventId = evt.Id,
            Name = "GA",
            Price = unitPrice,
            TotalQuantity = 10,
            ReservedQuantity = quantity,
            SoldQuantity = 0,
            SaleStartsAt = now.AddDays(-1),
            SaleEndsAt = now.AddDays(5)
        };
        db.TicketTypes.Add(ticketType);

        var reservation = new Reservation
        {
            UserId = buyer.Id,
            EventId = evt.Id,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Status = ReservationStatus.Active,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(10)
        };
        db.Reservations.Add(reservation);
        db.ReservationItems.Add(new ReservationItem
        {
            ReservationId = reservation.Id,
            TicketTypeId = ticketType.Id,
            Quantity = quantity
        });

        var orderCode = $"EGO-{Guid.NewGuid():N}";
        var order = new Order
        {
            OrderCode = orderCode,
            UserId = buyer.Id,
            EventId = evt.Id,
            ReservationId = reservation.Id,
            CustomerName = "Buyer",
            CustomerEmail = buyer.Email!,
            CustomerPhone = "0912345678",
            TotalAmount = amount,
            Currency = "VND",
            Status = OrderStatus.PendingPayment,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(10)
        };
        db.Orders.Add(order);
        db.OrderItems.Add(new OrderItem
        {
            OrderId = order.Id,
            TicketTypeId = ticketType.Id,
            TicketTypeName = "GA",
            UnitPrice = unitPrice,
            Quantity = quantity
        });

        await db.SaveChangesAsync();
        return (buyer.Id, order.Id, orderCode);
    }
}
