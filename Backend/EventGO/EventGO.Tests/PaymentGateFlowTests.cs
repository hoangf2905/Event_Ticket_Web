using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Application.Events;
using EventGO.Application.Payments;
using EventGO.Application.Reservations;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Payments;
using EventGO.Infrastructure.Persistence;
using EventGO.Infrastructure.Reservations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EventGO.Tests;

public sealed class PaymentGateFlowTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private const string GatewaySecret = "paymentgate_super_secret_42";
    private static readonly Guid MusicCategoryId = Guid.Parse("0d6f2a1e-6c1b-4b1e-9a51-1f0a8d6e3b01");

    private readonly AuthApiFactory _baseFactory = new();
    private readonly FakePaymentGatewayClient _gatewayClient = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Reservation:Duration", "00:10:00");
            builder.UseSetting("PaymentGate:Secret", GatewaySecret);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEventApprovalNotifier>();
                services.AddSingleton<IEventApprovalNotifier>(new CapturingEventApprovalNotifier());
                services.RemoveAll<IReservationDatabaseOperations>();
                services.AddScoped<IReservationDatabaseOperations, TestReservationDatabaseOperations>();
                services.RemoveAll<IPaymentGatewayClient>();
                services.AddSingleton<IPaymentGatewayClient>(_gatewayClient);
            });
        });

        _client = _factory.CreateClient();
        _gatewayClient.WebhookInvoker = async (payload, signature, ct) =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments/callback");
            request.Headers.TryAddWithoutValidation("X-Signature", signature);
            request.Content = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json");
            return await _client.SendAsync(request, ct);
        };

        await _baseFactory.InitializeDatabaseAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _baseFactory.DisposeAsync();
    }

    [Fact]
    public async Task Full_checkout_create_notify_callback_status_and_ticket_issuance_succeeds()
    {
        var (token, userId) = await CreateUserAsync("buyer");
        var (eventId, ticketTypeId) = await SeedPublishedEventAsync(userId, price: 250_000m, quantity: 10);

        // 1. Reserve 2 tickets
        var reserveResponse = await SendJsonAsync(
            HttpMethod.Post,
            "/api/reservations",
            token,
            new
            {
                eventId,
                items = new[] { new { ticketTypeId, quantity = 2 } }
            },
            idempotencyKey: Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Created, reserveResponse.StatusCode);
        var reservation = await reserveResponse.Content.ReadFromJsonAsync<JsonElement>();
        var reservationId = reservation.GetProperty("id").GetGuid();

        // 2. Create order
        var orderResponse = await SendJsonAsync(
            HttpMethod.Post,
            "/api/orders",
            token,
            new
            {
                reservationId,
                customerName = "Nguyen Van A",
                customerEmail = "buyer@example.com",
                customerPhone = "0901234567"
            });
        Assert.Equal(HttpStatusCode.Created, orderResponse.StatusCode);
        var order = await orderResponse.Content.ReadFromJsonAsync<JsonElement>();
        var orderId = order.GetProperty("id").GetGuid();
        Assert.Equal(500_000m, order.GetProperty("totalAmount").GetDecimal());

        // 3. Create payment via PaymentGate (generates HMAC + VietQR)
        var createPayResponse = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments/create",
            token,
            new { orderId, paymentMethod = "VNPAY" });
        Assert.Equal(HttpStatusCode.Created, createPayResponse.StatusCode);
        var createdPay = await createPayResponse.Content.ReadFromJsonAsync<JsonElement>();

        var bookingId = createdPay.GetProperty("bookingId").GetString()!;
        var buildId = createdPay.GetProperty("buildId").GetString()!;
        Assert.StartsWith("EGO-", bookingId);
        Assert.StartsWith("PG-", buildId);
        Assert.Equal("PENDING", createdPay.GetProperty("status").GetString());
        Assert.Equal("MB", createdPay.GetProperty("bankId").GetString());
        Assert.Equal("TRINH NGOC HOANG", createdPay.GetProperty("accountName").GetString());
        Assert.Equal("0353910608", createdPay.GetProperty("accountNumber").GetString());
        Assert.Equal(500_000m, createdPay.GetProperty("amount").GetDecimal());
        Assert.Contains("https://img.vietqr.io/image/MB-0353910608-qr_only.png?amount=500000",
            createdPay.GetProperty("qrUrl").GetString());

        // Calling /create again returns cached buildId idempotently
        var createPayAgain = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments/create",
            token,
            new { orderId });
        Assert.Equal(HttpStatusCode.Created, createPayAgain.StatusCode);
        Assert.Equal(buildId, (await createPayAgain.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("buildId").GetString());
        Assert.Equal(1, _gatewayClient.CreateCalls);

        // 4. Status is PENDING before callback
        var statusBefore = await SendJsonAsync(HttpMethod.Get, $"/api/payments/status/{orderId}", token);
        Assert.Equal(HttpStatusCode.OK, statusBefore.StatusCode);
        Assert.Equal("PENDING", (await statusBefore.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        // 5. Notify paid -> triggers PaymentGate callback -> webhook -> issues tickets
        var notifyResponse = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments/notify-paid",
            token,
            new { orderId });
        Assert.Equal(HttpStatusCode.OK, notifyResponse.StatusCode);
        var notifyJson = await notifyResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SUCCESS", notifyJson.GetProperty("status").GetString());

        // 6. Status polling by both orderId and bookingId returns SUCCESS
        var statusByOrder = await SendJsonAsync(HttpMethod.Get, $"/api/payments/status/{orderId}", token);
        Assert.Equal("SUCCESS", (await statusByOrder.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        var statusByBooking = await SendJsonAsync(HttpMethod.Get, $"/api/payments/status/{bookingId}", token);
        Assert.Equal("SUCCESS", (await statusByBooking.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        // 7. Tickets are issued
        var myTicketsResponse = await SendJsonAsync(HttpMethod.Get, "/api/tickets/mine", token);
        Assert.Equal(HttpStatusCode.OK, myTicketsResponse.StatusCode);
        var tickets = await myTicketsResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, tickets.GetArrayLength());
    }

    [Fact]
    public async Task Callback_rejects_invalid_signature_and_stale_timestamp_and_create_handles_outage_and_free_order()
    {
        var (token, userId) = await CreateUserAsync("secbuyer");
        var (otherToken, _) = await CreateUserAsync("otherbuyer");
        var (eventId, paidTypeId) = await SeedPublishedEventAsync(userId, price: 100_000m, quantity: 5);
        var (freeEventId, freeTypeId) = await SeedPublishedEventAsync(userId, price: 0m, quantity: 5);

        // Paid order
        var paidOrderId = await CreateOrderAsync(token, eventId, paidTypeId, 1);

        // Other user cannot create payment for someone else's order -> 404
        var forbiddenPay = await SendJsonAsync(HttpMethod.Post, "/api/payments/create", otherToken, new { orderId = paidOrderId });
        Assert.Equal(HttpStatusCode.NotFound, forbiddenPay.StatusCode);

        // Gateway unavailable -> 502
        _gatewayClient.SimulateOutage = true;
        var outagePay = await SendJsonAsync(HttpMethod.Post, "/api/payments/create", token, new { orderId = paidOrderId });
        Assert.Equal(HttpStatusCode.BadGateway, outagePay.StatusCode);
        _gatewayClient.SimulateOutage = false;

        // Create payment successfully
        var createdPay = await (await SendJsonAsync(HttpMethod.Post, "/api/payments/create", token, new { orderId = paidOrderId }))
            .Content.ReadFromJsonAsync<JsonElement>();
        var buildId = createdPay.GetProperty("buildId").GetString()!;
        var bookingId = createdPay.GetProperty("bookingId").GetString()!;
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        // Invalid signature webhook -> 401
        using (var badSigReq = new HttpRequestMessage(HttpMethod.Post, "/api/payments/callback"))
        {
            badSigReq.Headers.TryAddWithoutValidation("X-Signature", "deadbeef");
            badSigReq.Content = JsonContent.Create(new
            {
                build_id = buildId,
                booking_id = bookingId,
                amount = 100_000,
                status = "SUCCESS",
                timestamp = ts
            });
            var badSigResp = await _client.SendAsync(badSigReq);
            Assert.Equal(HttpStatusCode.Unauthorized, badSigResp.StatusCode);
        }

        // Stale timestamp (> 300s) -> 401
        var staleTs = ts - 600;
        var staleSig = PaymentGateSignatures.SignWebhook(buildId, bookingId, 100_000, "SUCCESS", staleTs, GatewaySecret);
        using (var staleReq = new HttpRequestMessage(HttpMethod.Post, "/api/payments/callback"))
        {
            staleReq.Headers.TryAddWithoutValidation("X-Signature", staleSig);
            staleReq.Content = JsonContent.Create(new
            {
                build_id = buildId,
                booking_id = bookingId,
                amount = 100_000,
                status = "SUCCESS",
                timestamp = staleTs
            });
            var staleResp = await _client.SendAsync(staleReq);
            Assert.Equal(HttpStatusCode.Unauthorized, staleResp.StatusCode);
        }

        // Amount mismatch with valid signature -> 400
        var mismatchSig = PaymentGateSignatures.SignWebhook(buildId, bookingId, 50_000, "SUCCESS", ts, GatewaySecret);
        using (var mismatchReq = new HttpRequestMessage(HttpMethod.Post, "/api/payments/callback"))
        {
            mismatchReq.Headers.TryAddWithoutValidation("X-Signature", mismatchSig);
            mismatchReq.Content = JsonContent.Create(new
            {
                build_id = buildId,
                booking_id = bookingId,
                amount = 50_000,
                status = "SUCCESS",
                timestamp = ts
            });
            var mismatchResp = await _client.SendAsync(mismatchReq);
            Assert.Equal(HttpStatusCode.BadRequest, mismatchResp.StatusCode);
        }

        // Free ticket order -> completes immediately without calling PaymentGate
        var freeOrderId = await CreateOrderAsync(token, freeEventId, freeTypeId, 1);
        var beforeCalls = _gatewayClient.CreateCalls;
        var freePay = await SendJsonAsync(HttpMethod.Post, "/api/payments/create", token, new { orderId = freeOrderId });
        Assert.Equal(HttpStatusCode.Created, freePay.StatusCode);
        var freeJson = await freePay.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SUCCESS", freeJson.GetProperty("status").GetString());
        Assert.Equal(beforeCalls, _gatewayClient.CreateCalls);
    }

    // UC07 ngoại lệ 5, BR01, FR19: sự kiện tạm dừng, bị ẩn, chờ duyệt lại hay đã hủy
    // thì từ chối tạo đơn, kể cả từ giữ chỗ tạo lúc còn mở bán.
    [Theory]
    [InlineData(EventStatus.Paused)]
    [InlineData(EventStatus.Hidden)]
    [InlineData(EventStatus.PendingApproval)]
    [InlineData(EventStatus.Cancelled)]
    public async Task Order_cannot_be_created_after_event_stops_selling(EventStatus status)
    {
        var (token, userId) = await CreateUserAsync("buyer");
        var (eventId, ticketTypeId) = await SeedPublishedEventAsync(userId, price: 100_000m, quantity: 10);
        var reserve = await SendJsonAsync(
            HttpMethod.Post,
            "/api/reservations",
            token,
            new { eventId, items = new[] { new { ticketTypeId, quantity = 1 } } },
            idempotencyKey: Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Created, reserve.StatusCode);
        var reservationId = (await reserve.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await SetEventStatusAsync(eventId, status);

        var order = await SendJsonAsync(
            HttpMethod.Post,
            "/api/orders",
            token,
            new
            {
                reservationId,
                customerName = "Buyer",
                customerEmail = "buyer@example.com",
                customerPhone = "0901234567"
            });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, order.StatusCode);
        Assert.Equal("EVENT_NOT_SALEABLE",
            (await order.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("code").GetString());
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.False(await db.Orders.AnyAsync(x => x.EventId == eventId));
    }

    // BR01, FR19: ngừng bán thì không mở giao dịch thanh toán mới cho đơn đang chờ.
    [Theory]
    [InlineData(EventStatus.Paused)]
    [InlineData(EventStatus.Hidden)]
    [InlineData(EventStatus.PendingApproval)]
    [InlineData(EventStatus.Cancelled)]
    public async Task Payment_cannot_be_started_after_event_stops_selling(EventStatus status)
    {
        var (token, userId) = await CreateUserAsync("buyer");
        var (eventId, ticketTypeId) = await SeedPublishedEventAsync(userId, price: 100_000m, quantity: 10);
        var orderId = await CreateOrderAsync(token, eventId, ticketTypeId, 1);
        await SetEventStatusAsync(eventId, status);

        var created = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments/create",
            token,
            new { orderId, paymentMethod = "VNPAY" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, created.StatusCode);
        Assert.Equal("Sự kiện đang tạm dừng bán vé hoặc không còn mở bán, không thể thanh toán.",
            (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("message").GetString());
        Assert.Equal(0, _gatewayClient.CreateCalls);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.False(await db.Payments.AnyAsync(x => x.OrderId == orderId));
    }

    // UC08 luồng 4A, BR02: tiền đã chuyển trước khi tạm dừng thì callback vẫn được
    // xử lý và vé vẫn phát hành.
    [Fact]
    public async Task Payment_started_before_pause_still_completes()
    {
        var (token, userId) = await CreateUserAsync("buyer");
        var (eventId, ticketTypeId) = await SeedPublishedEventAsync(userId, price: 100_000m, quantity: 10);
        var orderId = await CreateOrderAsync(token, eventId, ticketTypeId, 1);
        Assert.Equal(HttpStatusCode.Created, (await SendJsonAsync(
            HttpMethod.Post, "/api/payments/create", token, new { orderId, paymentMethod = "VNPAY" })).StatusCode);
        await SetEventStatusAsync(eventId, EventStatus.Paused);

        var notified = await SendJsonAsync(HttpMethod.Post, "/api/payments/notify-paid", token, new { orderId });

        Assert.Equal(HttpStatusCode.OK, notified.StatusCode);
        Assert.Equal("SUCCESS", (await notified.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        var tickets = await SendJsonAsync(HttpMethod.Get, "/api/tickets/mine", token);
        Assert.Equal(1, (await tickets.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength());
    }

    private async Task SetEventStatusAsync(Guid eventId, EventStatus status)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var evt = await db.Events.SingleAsync(x => x.Id == eventId);
        evt.Status = status;
        await db.SaveChangesAsync();
    }

    private async Task<Guid> CreateOrderAsync(string token, Guid eventId, Guid ticketTypeId, int quantity)
    {
        var reserve = await SendJsonAsync(
            HttpMethod.Post,
            "/api/reservations",
            token,
            new { eventId, items = new[] { new { ticketTypeId, quantity } } },
            idempotencyKey: Guid.NewGuid().ToString("N"));
        reserve.EnsureSuccessStatusCode();
        var reservationId = (await reserve.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var order = await SendJsonAsync(
            HttpMethod.Post,
            "/api/orders",
            token,
            new
            {
                reservationId,
                customerName = "Buyer",
                customerEmail = "buyer@example.com",
                customerPhone = "0901234567"
            });
        order.EnsureSuccessStatusCode();
        return (await order.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<(Guid EventId, Guid TicketTypeId)> SeedPublishedEventAsync(
        Guid ownerId,
        decimal price,
        int quantity)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();

        var org = new Organization { Name = "Concert Org", ContactEmail = "org@example.com" };
        var startsAt = DateTimeOffset.UtcNow.AddDays(10);
        var evt = new Event
        {
            OrganizationId = org.Id,
            CategoryId = MusicCategoryId,
            CreatedByUserId = ownerId,
            Title = $"Event {Guid.NewGuid():N}",
            Slug = $"event-{Guid.NewGuid():N}",
            Description = "Concert",
            VenueName = "Stadium",
            Address = "123 Main",
            City = "HCM",
            StartsAt = startsAt,
            EndsAt = startsAt.AddHours(3),
            Status = EventStatus.Published,
            PublishedAt = DateTimeOffset.UtcNow
        };
        var tt = new TicketType
        {
            EventId = evt.Id,
            Name = price == 0 ? "Free" : "VIP",
            Price = price,
            Currency = "VND",
            TotalQuantity = quantity,
            MaxQuantityPerOrder = 5,
            SaleStartsAt = DateTimeOffset.UtcNow.AddHours(-1),
            SaleEndsAt = startsAt,
            IsActive = true
        };

        db.Organizations.Add(org);
        db.Events.Add(evt);
        db.TicketTypes.Add(tt);
        await db.SaveChangesAsync();

        return (evt.Id, tt.Id);
    }

    private async Task<(string Token, Guid UserId)> CreateUserAsync(string prefix)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";
        var user = await _baseFactory.CreateUserAsync(email, ValidPassword, role: SystemRoles.Customer);
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = ValidPassword });
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
        return (token, user.Id);
    }

    private async Task<HttpResponseMessage> SendJsonAsync(
        HttpMethod method,
        string path,
        string token,
        object? body = null,
        string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (!string.IsNullOrEmpty(idempotencyKey))
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }
        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        return await _client.SendAsync(request);
    }

    private sealed class FakePaymentGatewayClient : IPaymentGatewayClient
    {
        private readonly ConcurrentDictionary<string, (string BookingId, long Amount)> _transactions = new();

        public int CreateCalls { get; private set; }

        public bool SimulateOutage { get; set; }

        public Func<object, string, CancellationToken, Task<HttpResponseMessage>>? WebhookInvoker { get; set; }

        public Task<PaymentGateBuildResult> CreateBuildPaymentAsync(
            string bookingId,
            long amount,
            long timestamp,
            string signature,
            CancellationToken cancellationToken = default)
        {
            if (SimulateOutage)
            {
                throw new PaymentGatewayException("Simulated PaymentGate outage", isUnavailable: true);
            }

            var expected = PaymentGateSignatures.SignCreatePayment(bookingId, amount, timestamp, GatewaySecret);
            if (!string.Equals(expected, signature, StringComparison.OrdinalIgnoreCase))
            {
                throw new PaymentGatewayException("Invalid signature", isUnavailable: false, statusCode: 401);
            }

            CreateCalls++;
            var buildId = $"PG-{Guid.NewGuid():N}"[..15].ToUpperInvariant();
            _transactions[buildId] = (bookingId, amount);

            return Task.FromResult(new PaymentGateBuildResult(
                buildId,
                "MB",
                "TRINH NGOC HOANG",
                "0353910608",
                "Giao dịch được tạo thành công"));
        }

        public async Task TriggerCallbackAsync(
            string buildId,
            CancellationToken cancellationToken = default)
        {
            if (SimulateOutage)
            {
                throw new PaymentGatewayException("Simulated PaymentGate outage", isUnavailable: true);
            }

            if (!_transactions.TryGetValue(buildId, out var tx))
            {
                throw new PaymentGatewayException($"build_id '{buildId}' not found", isUnavailable: false, statusCode: 404);
            }

            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var sig = PaymentGateSignatures.SignWebhook(
                buildId,
                tx.BookingId,
                tx.Amount,
                "SUCCESS",
                ts,
                GatewaySecret);

            var payload = new
            {
                build_id = buildId,
                booking_id = tx.BookingId,
                amount = tx.Amount,
                status = "SUCCESS",
                timestamp = ts
            };

            if (WebhookInvoker is not null)
            {
                var resp = await WebhookInvoker(payload, sig, cancellationToken);
                if (!resp.IsSuccessStatusCode)
                {
                    throw new PaymentGatewayException(
                        $"Webhook rejected: {resp.StatusCode}",
                        isUnavailable: false,
                        statusCode: (int)resp.StatusCode);
                }
            }
        }
    }
}
