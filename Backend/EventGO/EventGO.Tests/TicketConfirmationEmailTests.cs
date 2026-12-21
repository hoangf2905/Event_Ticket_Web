using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EventGO.Application.Events;
using EventGO.Application.Payments;
using EventGO.Application.Reservations;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Authentication;
using EventGO.Infrastructure.Payments;
using EventGO.Infrastructure.Persistence;
using EventGO.Infrastructure.Tickets;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EventGO.Tests;

public sealed class TicketConfirmationEmailTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private const string GatewaySecret = "paymentgate_super_secret_42";
    private static readonly Guid MusicCategoryId = Guid.Parse("0d6f2a1e-6c1b-4b1e-9a51-1f0a8d6e3b01");

    private readonly AuthApiFactory _baseFactory = new();
    private readonly FakePaymentGatewayClient _gatewayClient = new();
    private readonly CapturingTicketEmailSender _emailSender = new();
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
                services.RemoveAll<ITicketEmailSender>();
                services.AddSingleton<ITicketEmailSender>(_emailSender);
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
    public async Task Paid_order_sends_single_confirmation_email_with_valid_qr_tokens_and_ignores_duplicate_webhook()
    {
        var (token, userId) = await CreateUserAsync("buyer");
        var (eventId, ticketTypeId) = await SeedPublishedEventAsync(userId, price: 250_000m, quantity: 10);

        var orderId = await ReserveAndCreateOrderAsync(token, eventId, ticketTypeId, quantity: 2, "customer@eventgo.test");

        var createPay = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments/create",
            token,
            new { orderId, paymentMethod = "VNPAY" });
        Assert.Equal(HttpStatusCode.Created, createPay.StatusCode);
        var createdPay = await createPay.Content.ReadFromJsonAsync<JsonElement>();
        var buildId = createdPay.GetProperty("buildId").GetString()!;
        var bookingId = createdPay.GetProperty("bookingId").GetString()!;

        // Chưa thanh toán xong thì chưa gửi email.
        Assert.Empty(_emailSender.Sent);

        // Kích hoạt webhook lần 1 -> hoàn tất đơn, phát hành 2 vé, gửi đúng 1 email.
        var notify = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments/notify-paid",
            token,
            new { orderId });
        Assert.Equal(HttpStatusCode.OK, notify.StatusCode);

        var sent = Assert.Single(_emailSender.Sent);
        Assert.Equal(bookingId, sent.OrderCode);
        Assert.Equal("customer@eventgo.test", sent.RecipientEmail);
        Assert.Equal("Nguyen Van A", sent.CustomerName);
        Assert.Equal(500_000m, sent.TotalAmount);
        Assert.Equal(2, sent.Tickets.Count);

        // Kiểm tra QrToken gửi trong email khớp SHA256 QrTokenHash lưu trong DB.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            var dbTickets = await db.Tickets.AsNoTracking().ToListAsync();
            Assert.Equal(2, dbTickets.Count);
            foreach (var emailTicket in sent.Tickets)
            {
                var matched = Assert.Single(dbTickets, t => t.TicketCode == emailTicket.TicketCode);
                Assert.Equal(matched.QrTokenHash, TicketQrTokens.Hash(emailTicket.QrToken));
            }
        }

        // Gọi lại webhook lần 2 (AlreadyCompleted = true) -> không gửi email trùng.
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var duplicateSig = PaymentGateSignatures.SignWebhook(buildId, bookingId, 500_000, "SUCCESS", ts, GatewaySecret);
        using var duplicateReq = new HttpRequestMessage(HttpMethod.Post, "/api/payments/callback");
        duplicateReq.Headers.TryAddWithoutValidation("X-Signature", duplicateSig);
        duplicateReq.Content = JsonContent.Create(new
        {
            build_id = buildId,
            booking_id = bookingId,
            amount = 500_000,
            status = "SUCCESS",
            timestamp = ts
        });
        var duplicateResp = await _client.SendAsync(duplicateReq);
        Assert.Equal(HttpStatusCode.OK, duplicateResp.StatusCode);
        Assert.Single(_emailSender.Sent);
    }

    [Fact]
    public async Task Free_order_sends_single_confirmation_email_with_tickets()
    {
        var (token, userId) = await CreateUserAsync("freebuyer");
        var (eventId, ticketTypeId) = await SeedPublishedEventAsync(userId, price: 0m, quantity: 5);

        var orderId = await ReserveAndCreateOrderAsync(token, eventId, ticketTypeId, quantity: 1, "free@eventgo.test");

        var createPay = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments/create",
            token,
            new { orderId, paymentMethod = "VNPAY" });
        Assert.Equal(HttpStatusCode.Created, createPay.StatusCode);
        var createdPay = await createPay.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SUCCESS", createdPay.GetProperty("status").GetString());

        var sent = Assert.Single(_emailSender.Sent);
        Assert.Equal("free@eventgo.test", sent.RecipientEmail);
        Assert.Equal(0m, sent.TotalAmount);
        Assert.Single(sent.Tickets);
    }

    [Fact]
    public async Task Email_sender_failure_does_not_fail_payment_callback()
    {
        _emailSender.ThrowOnSend = new InvalidOperationException("SMTP down");

        var (token, userId) = await CreateUserAsync("resilient");
        var (eventId, ticketTypeId) = await SeedPublishedEventAsync(userId, price: 150_000m, quantity: 5);

        var orderId = await ReserveAndCreateOrderAsync(token, eventId, ticketTypeId, quantity: 1, "resilient@eventgo.test");

        var createPay = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments/create",
            token,
            new { orderId, paymentMethod = "VNPAY" });
        Assert.Equal(HttpStatusCode.Created, createPay.StatusCode);
        var createdPay = await createPay.Content.ReadFromJsonAsync<JsonElement>();
        var buildId = createdPay.GetProperty("buildId").GetString()!;
        var bookingId = createdPay.GetProperty("bookingId").GetString()!;

        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var sig = PaymentGateSignatures.SignWebhook(buildId, bookingId, 150_000, "SUCCESS", ts, GatewaySecret);
        using var callbackReq = new HttpRequestMessage(HttpMethod.Post, "/api/payments/callback");
        callbackReq.Headers.TryAddWithoutValidation("X-Signature", sig);
        callbackReq.Content = JsonContent.Create(new
        {
            build_id = buildId,
            booking_id = bookingId,
            amount = 150_000,
            status = "SUCCESS",
            timestamp = ts
        });

        var callbackResp = await _client.SendAsync(callbackReq);
        Assert.Equal(HttpStatusCode.OK, callbackResp.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(1, await db.Tickets.CountAsync());
    }

    [Fact]
    public async Task Smtp_ticket_email_sender_skips_gracefully_when_smtp_not_configured()
    {
        var sender = new SmtpTicketEmailSender(
            Options.Create(new PasswordResetEmailOptions()),
            NullLogger<SmtpTicketEmailSender>.Instance);

        var exception = await Record.ExceptionAsync(() =>
            sender.SendOrderConfirmationAsync(new OrderTicketEmailNotification(
                "EGO-TEST",
                "buyer@example.com",
                "Buyer",
                "Concert",
                DateTimeOffset.UtcNow.AddDays(3),
                "Nhà hát Lớn",
                "Hà Nội",
                200_000m,
                "VND",
                [new OrderTicketEmailItem("EG12345678", "VIP", "sample-qr-token")])));

        Assert.Null(exception);
    }

    private async Task<Guid> ReserveAndCreateOrderAsync(
        string token,
        Guid eventId,
        Guid ticketTypeId,
        int quantity,
        string customerEmail)
    {
        var reserveResponse = await SendJsonAsync(
            HttpMethod.Post,
            "/api/reservations",
            token,
            new
            {
                eventId,
                items = new[] { new { ticketTypeId, quantity } }
            },
            idempotencyKey: Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Created, reserveResponse.StatusCode);
        var reservationId = (await reserveResponse.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("id").GetGuid();

        var orderResponse = await SendJsonAsync(
            HttpMethod.Post,
            "/api/orders",
            token,
            new
            {
                reservationId,
                customerName = "Nguyen Van A",
                customerEmail,
                customerPhone = "0901234567"
            });
        Assert.Equal(HttpStatusCode.Created, orderResponse.StatusCode);
        return (await orderResponse.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("id").GetGuid();
    }

    private async Task<(string Token, Guid UserId)> CreateUserAsync(string prefix)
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

        var doc = await login.Content.ReadFromJsonAsync<JsonElement>();
        return (
            doc.GetProperty("accessToken").GetString()!,
            doc.GetProperty("user").GetProperty("id").GetGuid());
    }

    private async Task<(Guid EventId, Guid TicketTypeId)> SeedPublishedEventAsync(
        Guid creatorUserId,
        decimal price,
        int quantity)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();

        var now = DateTimeOffset.UtcNow;
        var org = new Organization { Name = "Email Test Org", IsActive = true };
        db.Organizations.Add(org);
        db.OrganizationMembers.Add(new OrganizationMember
        {
            OrganizationId = org.Id,
            UserId = creatorUserId,
            Role = OrganizationMemberRole.Owner,
            IsActive = true
        });

        var evt = new Event
        {
            OrganizationId = org.Id,
            CategoryId = MusicCategoryId,
            CreatedByUserId = creatorUserId,
            Title = "Đêm nhạc Email Test",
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
            Description = "Vé VIP",
            Price = price,
            Currency = "VND",
            TotalQuantity = quantity,
            MaxQuantityPerOrder = 4,
            SaleStartsAt = now.AddDays(-1),
            SaleEndsAt = now.AddDays(4),
            IsActive = true,
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        db.TicketTypes.Add(ticketType);

        await db.SaveChangesAsync();
        return (evt.Id, ticketType.Id);
    }

    private async Task<HttpResponseMessage> SendJsonAsync(
        HttpMethod method,
        string path,
        string token,
        object body,
        string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }
        return await _client.SendAsync(request);
    }

    private sealed class CapturingTicketEmailSender : ITicketEmailSender
    {
        public ConcurrentQueue<OrderTicketEmailNotification> Sent { get; } = new();
        public Exception? ThrowOnSend { get; set; }

        public Task SendOrderConfirmationAsync(
            OrderTicketEmailNotification notification,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSend is not null)
            {
                throw ThrowOnSend;
            }

            Sent.Enqueue(notification);
            return Task.CompletedTask;
        }
    }

    private sealed class FakePaymentGatewayClient : IPaymentGatewayClient
    {
        private readonly ConcurrentDictionary<string, (string BookingId, long Amount)> _transactions = new();

        public Func<object, string, CancellationToken, Task<HttpResponseMessage>>? WebhookInvoker { get; set; }

        public Task<PaymentGateBuildResult> CreateBuildPaymentAsync(
            string bookingId,
            long amount,
            long timestamp,
            string signature,
            CancellationToken cancellationToken = default)
        {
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
            if (!_transactions.TryGetValue(buildId, out var tx))
            {
                throw new PaymentGatewayException("Not found", isUnavailable: false, statusCode: 404);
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

            var response = await WebhookInvoker!(payload, sig, cancellationToken);
            response.EnsureSuccessStatusCode();
        }
    }
}
