using System.Net;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// FR61 / UC24 bước 1–4: Admin tra cứu đơn hàng toàn hệ thống theo mã đơn, email,
/// sự kiện hoặc trạng thái và xem chi tiết đơn kèm lịch sử trạng thái.
/// </summary>
public sealed class AdminOrdersApiTests : IAsyncLifetime
{
    private readonly AuthApiFactory _factory = new();
    private HttpClient _client = null!;
    private CheckInTestKit _kit = null!;
    private string _adminToken = null!;
    private CheckInTestKit.Organizer _organizer = null!;

    public async ValueTask InitializeAsync()
    {
        _client = _factory.CreateClient();
        _kit = new CheckInTestKit(_factory, _client);
        await _kit.InitializeAsync();
        _adminToken = (await _kit.CreateAccountAsync("admin", SystemRoles.PlatformAdmin)).Token;
        _organizer = await _kit.CreateOrganizerAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Only_platform_admin_can_search_orders()
    {
        var customer = await _kit.CreateAccountAsync("customer", SystemRoles.Customer);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/admin/orders")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await _kit.SendAsync(HttpMethod.Get, "/api/admin/orders", customer.Token)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await _kit.SendAsync(HttpMethod.Get, $"/api/admin/orders/{Guid.NewGuid()}", customer.Token)).StatusCode);
        Assert.Equal(
            HttpStatusCode.OK,
            (await _kit.SendAsync(HttpMethod.Get, "/api/admin/orders", _adminToken)).StatusCode);
    }

    [Fact]
    public async Task Search_filters_by_order_code_case_insensitively()
    {
        var eventId = await SeedEventAsync("Đêm nhạc");
        var wanted = await SeedOrderAsync(eventId);
        await SeedOrderAsync(eventId);

        // Mã lưu dạng EGO-<hex thường>; Admin gõ chữ hoa, chỉ một đoạn.
        var fragment = wanted.OrderCode[4..14].ToUpperInvariant();
        var (items, total) = await SearchAsync($"orderCode={fragment}");

        Assert.Equal(1, total);
        Assert.Equal(wanted.Id, Assert.Single(items).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Search_filters_by_email_event_and_title()
    {
        var concert = await SeedEventAsync("Đêm nhạc Trịnh");
        var forum = await SeedEventAsync("Diễn đàn khởi nghiệp");
        var byEmail = await SeedOrderAsync(concert, email: "Lan.Nguyen@Example.com");
        var atForum = await SeedOrderAsync(forum);

        var (emailItems, _) = await SearchAsync("email=lan.nguyen");
        Assert.Equal(byEmail.Id, Assert.Single(emailItems).GetProperty("id").GetGuid());

        var (eventItems, _) = await SearchAsync($"eventId={forum}");
        var forumRow = Assert.Single(eventItems);
        Assert.Equal(atForum.Id, forumRow.GetProperty("id").GetGuid());
        Assert.Equal("Diễn đàn khởi nghiệp", forumRow.GetProperty("eventTitle").GetString());

        var (titleItems, _) = await SearchAsync($"eventTitle={Uri.EscapeDataString("khởi nghiệp")}");
        Assert.Equal(atForum.Id, Assert.Single(titleItems).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Search_filters_by_status_and_created_range()
    {
        var eventId = await SeedEventAsync("Đêm nhạc");
        var now = DateTimeOffset.UtcNow;
        var paid = await SeedOrderAsync(eventId, status: OrderStatus.Paid, createdAt: now.AddDays(-2));
        var oldPaid = await SeedOrderAsync(eventId, status: OrderStatus.Paid, createdAt: now.AddDays(-20));
        await SeedOrderAsync(eventId, status: OrderStatus.Cancelled, createdAt: now.AddDays(-2));

        var (paidItems, paidTotal) = await SearchAsync("status=Paid");
        Assert.Equal(2, paidTotal);
        Assert.All(paidItems, x => Assert.Equal("Paid", x.GetProperty("status").GetString()));

        var from = Uri.EscapeDataString(now.AddDays(-7).ToString("O"));
        var (recent, _) = await SearchAsync($"status=Paid&from={from}");
        Assert.Equal(paid.Id, Assert.Single(recent).GetProperty("id").GetGuid());

        var to = Uri.EscapeDataString(now.AddDays(-7).ToString("O"));
        var (older, _) = await SearchAsync($"to={to}");
        Assert.Equal(oldPaid.Id, Assert.Single(older).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Expired_pending_orders_report_and_filter_as_expired()
    {
        var eventId = await SeedEventAsync("Đêm nhạc");
        var now = DateTimeOffset.UtcNow;
        var waiting = await SeedOrderAsync(eventId, createdAt: now.AddMinutes(-5), expiresAt: now.AddMinutes(10));
        var lapsed = await SeedOrderAsync(eventId, createdAt: now.AddHours(-1), expiresAt: now.AddMinutes(-45));

        var (pending, _) = await SearchAsync("status=PendingPayment");
        Assert.Equal(waiting.Id, Assert.Single(pending).GetProperty("id").GetGuid());

        var (expired, _) = await SearchAsync("status=Expired");
        var row = Assert.Single(expired);
        Assert.Equal(lapsed.Id, row.GetProperty("id").GetGuid());
        Assert.Equal("Expired", row.GetProperty("status").GetString());

        var detail = await GetDetailAsync(lapsed.Id);
        Assert.Equal("Expired", detail.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Search_pages_newest_first_with_total_count()
    {
        var eventId = await SeedEventAsync("Đêm nhạc");
        var now = DateTimeOffset.UtcNow;
        var oldest = await SeedOrderAsync(eventId, createdAt: now.AddHours(-3));
        var middle = await SeedOrderAsync(eventId, createdAt: now.AddHours(-2));
        var newest = await SeedOrderAsync(eventId, createdAt: now.AddHours(-1));

        var (first, total) = await SearchAsync("page=1&pageSize=2");
        Assert.Equal(3, total);
        Assert.Equal(
            [newest.Id, middle.Id],
            first.Select(x => x.GetProperty("id").GetGuid()).ToArray());

        var (second, _) = await SearchAsync("page=2&pageSize=2");
        Assert.Equal(oldest.Id, Assert.Single(second).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Search_with_no_match_returns_empty_list()
    {
        await SeedOrderAsync(await SeedEventAsync("Đêm nhạc"));

        var (items, total) = await SearchAsync("email=khong-co-ai");

        Assert.Empty(items);
        Assert.Equal(0, total);
    }

    [Theory]
    [InlineData("from=2026-12-10T00:00:00Z&to=2026-12-01T00:00:00Z")]
    [InlineData("pageSize=101")]
    [InlineData("page=0")]
    [InlineData("status=Unknown")]
    public async Task Invalid_query_returns_400(string query)
    {
        var response = await _kit.SendAsync(HttpMethod.Get, $"/api/admin/orders?{query}", _adminToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Detail_returns_customer_event_payments_tickets_and_history()
    {
        var eventId = await SeedEventAsync("Đêm nhạc Trịnh");
        var order = await SeedOrderAsync(eventId, email: "khach@example.com");
        var paidAt = order.CreatedAt.AddMinutes(3);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            var item = await db.OrderItems.SingleAsync(x => x.OrderId == order.Id);
            db.Payments.Add(new Payment
            {
                OrderId = order.Id,
                Provider = "VietQR",
                PaymentReference = "PAY-FAILED",
                Amount = order.TotalAmount,
                Status = PaymentStatus.Failed,
                FailureReason = "Hết thời gian chờ",
                CreatedAt = order.CreatedAt.AddMinutes(1),
                RowVersion = [1]
            });
            db.Payments.Add(new Payment
            {
                OrderId = order.Id,
                Provider = "VietQR",
                PaymentReference = "PAY-OK",
                ProviderTransactionId = "GW-123",
                Amount = order.TotalAmount,
                Status = PaymentStatus.Succeeded,
                CreatedAt = order.CreatedAt.AddMinutes(2),
                PaidAt = paidAt,
                RowVersion = [1]
            });
            db.Tickets.Add(new Ticket
            {
                OrderItemId = item.Id,
                TicketCode = "TKT-ADMIN-01",
                QrTokenHash = new string('a', 64),
                Status = TicketStatus.Used,
                IssuedAt = paidAt,
                UsedAt = paidAt.AddHours(1),
                RowVersion = [1]
            });
            var tracked = await db.Orders.SingleAsync(x => x.Id == order.Id);
            tracked.Status = OrderStatus.Paid;
            tracked.PaidAt = paidAt;
            await db.SaveChangesAsync();
        }

        var response = await _kit.SendAsync(HttpMethod.Get, $"/api/admin/orders/{order.Id}", _adminToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        var detail = JsonDocument.Parse(body).RootElement;

        Assert.Equal(order.OrderCode, detail.GetProperty("orderCode").GetString());
        Assert.Equal("Paid", detail.GetProperty("status").GetString());
        Assert.Equal("khach@example.com", detail.GetProperty("customerEmail").GetString());
        Assert.Equal("0900000000", detail.GetProperty("customerPhone").GetString());

        var evt = detail.GetProperty("event");
        Assert.Equal(eventId, evt.GetProperty("id").GetGuid());
        Assert.Equal("Đêm nhạc Trịnh", evt.GetProperty("title").GetString());
        Assert.Equal(_organizer.OrganizationId, evt.GetProperty("organizationId").GetGuid());
        Assert.Equal("Check-in Org", evt.GetProperty("organizationName").GetString());

        var item0 = Assert.Single(detail.GetProperty("items").EnumerateArray());
        Assert.Equal("Standard", item0.GetProperty("ticketTypeName").GetString());

        var payments = detail.GetProperty("payments").EnumerateArray().ToList();
        Assert.Equal(["PAY-FAILED", "PAY-OK"], payments.Select(x => x.GetProperty("paymentReference").GetString()));
        Assert.Equal("Hết thời gian chờ", payments[0].GetProperty("failureReason").GetString());
        Assert.Equal("GW-123", payments[1].GetProperty("providerTransactionId").GetString());

        var ticket = Assert.Single(detail.GetProperty("tickets").EnumerateArray());
        Assert.Equal("TKT-ADMIN-01", ticket.GetProperty("ticketCode").GetString());
        Assert.Equal("Used", ticket.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.String, ticket.GetProperty("usedAt").ValueKind);
        Assert.DoesNotContain(
            ticket.EnumerateObject(),
            x => x.Name.Contains("qr", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(new string('a', 64), body);

        var history = detail.GetProperty("statusHistory").EnumerateArray().ToList();
        Assert.Equal(2, history.Count);
        Assert.Equal(JsonValueKind.Null, history[0].GetProperty("fromStatus").ValueKind);
        Assert.Equal("PendingPayment", history[0].GetProperty("toStatus").GetString());
        Assert.Equal("PendingPayment", history[1].GetProperty("fromStatus").GetString());
        Assert.Equal("Paid", history[1].GetProperty("toStatus").GetString());
    }

    [Fact]
    public async Task Detail_of_unknown_order_returns_404()
    {
        var response = await _kit.SendAsync(HttpMethod.Get, $"/api/admin/orders/{Guid.NewGuid()}", _adminToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private Task<Guid> SeedEventAsync(string title) =>
        _kit.SeedEventAsync(_organizer.OrganizationId, _organizer.OwnerId, title: title);

    private async Task<Order> SeedOrderAsync(
        Guid eventId,
        OrderStatus status = OrderStatus.PendingPayment,
        string email = "khach@example.com",
        DateTimeOffset? createdAt = null,
        DateTimeOffset? expiresAt = null)
    {
        var created = createdAt ?? DateTimeOffset.UtcNow.AddMinutes(-5);
        var order = new Order
        {
            OrderCode = $"EGO-{Guid.NewGuid():N}",
            UserId = Guid.NewGuid(),
            EventId = eventId,
            ReservationId = Guid.NewGuid(),
            CustomerName = "Nguyễn Văn Khách",
            CustomerEmail = email,
            CustomerPhone = "0900000000",
            TotalAmount = 200_000m,
            Status = status,
            CreatedAt = created,
            ExpiresAt = expiresAt ?? created.AddMinutes(15),
            PaidAt = status == OrderStatus.Paid ? created.AddMinutes(2) : null,
            RowVersion = [1]
        };
        order.Items.Add(new OrderItem
        {
            OrderId = order.Id,
            TicketTypeId = Guid.NewGuid(),
            TicketTypeName = "Standard",
            UnitPrice = 100_000m,
            Quantity = 2
        });
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order;
    }

    private async Task<(List<JsonElement> Items, int Total)> SearchAsync(string query)
    {
        var response = await _kit.SendAsync(HttpMethod.Get, $"/api/admin/orders?{query}", _adminToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var total = int.Parse(response.Headers.GetValues("X-Total-Count").Single());
        var items = (await CheckInTestKit.ReadJsonAsync(response)).EnumerateArray().ToList();
        return (items, total);
    }

    private async Task<JsonElement> GetDetailAsync(Guid orderId)
    {
        var response = await _kit.SendAsync(HttpMethod.Get, $"/api/admin/orders/{orderId}", _adminToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await CheckInTestKit.ReadJsonAsync(response);
    }
}
