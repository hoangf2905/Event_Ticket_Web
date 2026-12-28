using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

public sealed class DashboardApiTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";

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
    public async Task Dashboard_endpoints_enforce_roles()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/organizer/dashboard")).StatusCode);

        var customerToken = await CreateAndLoginAsync("cust", SystemRoles.Customer);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync("/api/admin/dashboard", customerToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync("/api/organizer/dashboard", customerToken)).StatusCode);

        var organizerToken = await CreateAndLoginAsync("org", SystemRoles.Organizer);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync("/api/admin/dashboard", organizerToken)).StatusCode);
    }

    [Fact]
    public async Task Admin_and_organizer_dashboards_return_real_scoped_aggregates()
    {
        var adminToken = await CreateAndLoginAsync("admin", SystemRoles.PlatformAdmin);
        var orgAUser = await _factory.CreateUserAsync(UniqueEmail("orga"), ValidPassword, role: SystemRoles.Organizer);
        var orgBUser = await _factory.CreateUserAsync(UniqueEmail("orgb"), ValidPassword, role: SystemRoles.Organizer);
        var buyer = await _factory.CreateUserAsync(UniqueEmail("buyer"), ValidPassword, isActive: false);

        var orgAToken = await LoginAsync(orgAUser.Email!, ValidPassword);
        var now = DateTimeOffset.UtcNow;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();

            var category = new EventCategory { Name = "Âm nhạc", Slug = $"nhac-{Guid.NewGuid():N}" };
            var orgA = new Organization { Name = "Org A", ContactEmail = "a@ex.com", ContactPhone = "0900000001", Address = "HN", IsActive = true };
            var orgB = new Organization { Name = "Org B", ContactEmail = "b@ex.com", ContactPhone = "0900000002", Address = "HCM", IsActive = true };
            db.EventCategories.Add(category);
            db.Organizations.AddRange(orgA, orgB);
            db.OrganizationMembers.AddRange(
                new OrganizationMember { OrganizationId = orgA.Id, UserId = orgAUser.Id, Role = OrganizationMemberRole.Owner, IsActive = true },
                new OrganizationMember { OrganizationId = orgB.Id, UserId = orgBUser.Id, Role = OrganizationMemberRole.Owner, IsActive = true });

            var evtAPublished = MakeEvent(orgA.Id, category.Id, orgAUser.Id, EventStatus.Published, now);
            var evtAPending = MakeEvent(orgA.Id, category.Id, orgAUser.Id, EventStatus.PendingApproval, now);
            var evtBPublished = MakeEvent(orgB.Id, category.Id, orgBUser.Id, EventStatus.Published, now);
            db.Events.AddRange(evtAPublished, evtAPending, evtBPublished);

            var ttA = new TicketType { EventId = evtAPublished.Id, Name = "GA", Price = 200_000m, TotalQuantity = 10, SaleStartsAt = now.AddDays(-1), SaleEndsAt = now.AddDays(5) };
            var ttB = new TicketType { EventId = evtBPublished.Id, Name = "VIP", Price = 500_000m, TotalQuantity = 10, SaleStartsAt = now.AddDays(-1), SaleEndsAt = now.AddDays(5) };
            db.TicketTypes.AddRange(ttA, ttB);

            var resA1 = new Reservation { UserId = buyer.Id, EventId = evtAPublished.Id, IdempotencyKey = Guid.NewGuid().ToString("N"), ExpiresAt = now.AddMinutes(10), Status = ReservationStatus.Converted };
            var resA2 = new Reservation { UserId = buyer.Id, EventId = evtAPublished.Id, IdempotencyKey = Guid.NewGuid().ToString("N"), ExpiresAt = now.AddMinutes(10), Status = ReservationStatus.Active };
            var resB1 = new Reservation { UserId = buyer.Id, EventId = evtBPublished.Id, IdempotencyKey = Guid.NewGuid().ToString("N"), ExpiresAt = now.AddMinutes(10), Status = ReservationStatus.Converted };
            db.Reservations.AddRange(resA1, resA2, resB1);

            var orderAPaid = new Order { OrderCode = $"ORD-{Guid.NewGuid():N}"[..16], UserId = buyer.Id, EventId = evtAPublished.Id, ReservationId = resA1.Id, CustomerName = "Buyer", CustomerEmail = buyer.Email!, CustomerPhone = "0901234567", TotalAmount = 400_000m, Currency = "VND", Status = OrderStatus.Paid, CreatedAt = now, PaidAt = now, ExpiresAt = now.AddMinutes(10) };
            var orderAPending = new Order { OrderCode = $"ORD-{Guid.NewGuid():N}"[..16], UserId = buyer.Id, EventId = evtAPublished.Id, ReservationId = resA2.Id, CustomerName = "Buyer", CustomerEmail = buyer.Email!, CustomerPhone = "0901234567", TotalAmount = 999_000m, Currency = "VND", Status = OrderStatus.PendingPayment, CreatedAt = now, ExpiresAt = now.AddMinutes(10) };
            var orderBPaid = new Order { OrderCode = $"ORD-{Guid.NewGuid():N}"[..16], UserId = buyer.Id, EventId = evtBPublished.Id, ReservationId = resB1.Id, CustomerName = "Buyer", CustomerEmail = buyer.Email!, CustomerPhone = "0901234567", TotalAmount = 500_000m, Currency = "VND", Status = OrderStatus.Paid, CreatedAt = now, PaidAt = now, ExpiresAt = now.AddMinutes(10) };
            db.Orders.AddRange(orderAPaid, orderAPending, orderBPaid);

            var itemA = new OrderItem { OrderId = orderAPaid.Id, TicketTypeId = ttA.Id, TicketTypeName = "GA", UnitPrice = 200_000m, Quantity = 2 };
            var itemB = new OrderItem { OrderId = orderBPaid.Id, TicketTypeId = ttB.Id, TicketTypeName = "VIP", UnitPrice = 500_000m, Quantity = 1 };
            db.OrderItems.AddRange(itemA, itemB);

            db.Tickets.AddRange(
                new Ticket { OrderItemId = itemA.Id, TicketCode = "TKA00001", QrTokenHash = "H1", Status = TicketStatus.Used, IssuedAt = now, UsedAt = now },
                new Ticket { OrderItemId = itemA.Id, TicketCode = "TKA00002", QrTokenHash = "H2", Status = TicketStatus.Valid, IssuedAt = now },
                new Ticket { OrderItemId = itemA.Id, TicketCode = "TKA00003", QrTokenHash = "H3", Status = TicketStatus.Cancelled, IssuedAt = now },
                new Ticket { OrderItemId = itemB.Id, TicketCode = "TKB00001", QrTokenHash = "H4", Status = TicketStatus.Valid, IssuedAt = now });

            await db.SaveChangesAsync();
        }

        // Admin thấy toàn hệ thống (Paid: 400k + 500k = 900k; loại trừ Pending 999k và vé Cancelled).
        using var adminResp = await GetAsync("/api/admin/dashboard", adminToken);
        Assert.Equal(HttpStatusCode.OK, adminResp.StatusCode);
        var adminJson = await adminResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(900_000m, adminJson.GetProperty("totalTransactionAmount").GetDecimal());
        Assert.Equal(900_000m, adminJson.GetProperty("transactionAmountThisMonth").GetDecimal());
        Assert.Equal(2, adminJson.GetProperty("paidOrdersCount").GetInt32());
        Assert.Equal(4, adminJson.GetProperty("totalUsers").GetInt32());
        Assert.Equal(3, adminJson.GetProperty("activeUsers").GetInt32());
        Assert.Equal(4, adminJson.GetProperty("newUsersThisMonth").GetInt32());
        Assert.Equal(1, adminJson.GetProperty("pendingEventsCount").GetInt32());
        Assert.Equal(2, adminJson.GetProperty("publishedEventsCount").GetInt32());
        Assert.Equal(3, adminJson.GetProperty("totalActiveTickets").GetInt32());
        Assert.Equal(1, adminJson.GetProperty("checkedInTickets").GetInt32());

        // Organizer A chỉ thấy dữ liệu Org A (không lộ Org B 500k hay vé của Org B).
        using var orgResp = await GetAsync("/api/organizer/dashboard", orgAToken);
        Assert.Equal(HttpStatusCode.OK, orgResp.StatusCode);
        var orgJson = await orgResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, orgJson.GetProperty("totalEventsCount").GetInt32());
        Assert.Equal(1, orgJson.GetProperty("publishedEventsCount").GetInt32());
        Assert.Equal(2, orgJson.GetProperty("soldTicketsCount").GetInt32());
        Assert.Equal(1, orgJson.GetProperty("checkedInTicketsCount").GetInt32());
        Assert.Equal(1, orgJson.GetProperty("paidOrdersCount").GetInt32());
        Assert.Equal(400_000m, orgJson.GetProperty("totalRevenue").GetDecimal());
    }

    private static Event MakeEvent(Guid orgId, Guid categoryId, Guid createdBy, EventStatus status, DateTimeOffset now) =>
        new()
        {
            OrganizationId = orgId,
            CategoryId = categoryId,
            CreatedByUserId = createdBy,
            Title = $"Event {Guid.NewGuid():N}",
            Slug = $"evt-{Guid.NewGuid():N}",
            Description = "Desc",
            VenueName = "Venue",
            Address = "Addr",
            City = "Hà Nội",
            StartsAt = now.AddDays(3),
            EndsAt = now.AddDays(4),
            Status = status,
            CreatedAt = now
        };

    private async Task<HttpResponseMessage> GetAsync(string url, string token)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(req);
    }

    private async Task<string> CreateAndLoginAsync(string prefix, string role)
    {
        var email = UniqueEmail(prefix);
        await _factory.CreateUserAsync(email, ValidPassword, role: role);
        return await LoginAsync(email, ValidPassword);
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password });
        login.EnsureSuccessStatusCode();
        return (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    private static string UniqueEmail(string prefix) => $"{prefix}-{Guid.NewGuid():N}@example.com";
}
