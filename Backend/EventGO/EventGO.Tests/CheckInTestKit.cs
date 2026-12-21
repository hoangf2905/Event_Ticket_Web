using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Application.Events;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// Dựng dữ liệu cho test phân công nhân viên (UC20) và soát vé (UC21):
/// Ban tổ chức có tổ chức, sự kiện, vé đã bán và tài khoản Nhân viên check-in.
/// </summary>
internal sealed class CheckInTestKit(AuthApiFactory factory, HttpClient client)
{
    public const string ValidPassword = "Valid!Pass123";

    public sealed record Organizer(Guid OrganizationId, Guid OwnerId, string OwnerToken);

    public sealed record Account(Guid UserId, string Email, string Token);

    public sealed record SeededTicket(Guid TicketId, string QrToken, string TicketCode);

    /// <summary>
    /// Seed vé cần Order/Reservation/TicketType đầy đủ; tắt kiểm tra khóa ngoại để
    /// seed gọn như các test soát vé cũ. Unique index vẫn được SQLite kiểm tra.
    /// </summary>
    public async Task InitializeAsync()
    {
        await factory.InitializeDatabaseAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        await dbContext.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
    }

    public static string UniqueEmail(string prefix) => $"{prefix}-{Guid.NewGuid():N}@example.com";

    public async Task<Account> CreateAccountAsync(string prefix, string role)
    {
        var email = UniqueEmail(prefix);
        var user = await factory.CreateUserAsync(email, ValidPassword, role: role);
        return new(user.Id, email, await LoginAsync(email));
    }

    public Task<Account> CreateStaffAsync(string prefix = "staff") =>
        CreateAccountAsync(prefix, SystemRoles.CheckInStaff);

    public async Task<string> LoginAsync(string email)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = ValidPassword });
        response.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(response)).GetProperty("accessToken").GetString()!;
    }

    /// <summary>Tài khoản Ban tổ chức tạo tổ chức và là Owner.</summary>
    public async Task<Organizer> CreateOrganizerAsync()
    {
        var owner = await CreateAccountAsync("owner", SystemRoles.Organizer);
        var created = await SendAsync(
            HttpMethod.Post,
            "/api/organizations",
            owner.Token,
            new
            {
                name = "Check-in Org",
                contactEmail = UniqueEmail("org"),
                contactPhone = "0900000000",
                address = "Hà Nội"
            });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var organizationId = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();
        return new(organizationId, owner.UserId, owner.Token);
    }

    /// <summary>Thêm thành viên vào tổ chức (Manager phải là tài khoản Ban tổ chức, BR13).</summary>
    public async Task<Account> AddMemberAsync(
        Organizer organizer,
        OrganizationMemberRole role)
    {
        var account = await CreateAccountAsync(
            "member",
            role == OrganizationMemberRole.Staff ? SystemRoles.Customer : SystemRoles.Organizer);
        var added = await SendAsync(
            HttpMethod.Post,
            $"/api/organizations/{organizer.OrganizationId}/members",
            organizer.OwnerToken,
            new { email = account.Email, role = (int)role });
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        return account;
    }

    /// <summary>Mặc định: sự kiện đã xuất bản, bắt đầu sau 1 giờ (đang trong giờ check-in).</summary>
    public async Task<Guid> SeedEventAsync(
        Guid organizationId,
        Guid createdByUserId,
        EventStatus status = EventStatus.Published,
        DateTimeOffset? startsAt = null,
        DateTimeOffset? endsAt = null,
        string title = "Đêm nhạc check-in")
    {
        var start = startsAt ?? DateTimeOffset.UtcNow.AddHours(1);
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var evt = new Event
        {
            OrganizationId = organizationId,
            CategoryId = Guid.NewGuid(),
            CreatedByUserId = createdByUserId,
            Title = title,
            Slug = $"event-{Guid.NewGuid():N}",
            Description = "Test",
            VenueName = "Nhà hát Lớn",
            Address = "1 Tràng Tiền",
            City = "Hà Nội",
            StartsAt = start,
            EndsAt = endsAt ?? start.AddHours(4),
            Status = status,
            // Sự kiện từng được Admin duyệt thì có PublishedAt.
            PublishedAt = status is EventStatus.Draft or EventStatus.PendingApproval or EventStatus.Rejected
                ? null
                : DateTimeOffset.UtcNow.AddDays(-1),
            RowVersion = [1]
        };
        dbContext.Events.Add(evt);
        await dbContext.SaveChangesAsync();
        return evt.Id;
    }

    public async Task<SeededTicket> SeedTicketAsync(
        Guid eventId,
        Guid buyerId,
        OrderStatus orderStatus = OrderStatus.Paid,
        TicketStatus ticketStatus = TicketStatus.Valid)
    {
        var qrToken = $"qr-{Guid.NewGuid():N}";
        var ticketCode = $"TKT-{Guid.NewGuid():N}"[..18].ToUpperInvariant();
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var order = new Order
        {
            OrderCode = $"ORD-{Guid.NewGuid():N}"[..20],
            UserId = buyerId,
            EventId = eventId,
            ReservationId = Guid.NewGuid(),
            CustomerName = "Trần Thị Khách",
            CustomerEmail = "customer@example.com",
            CustomerPhone = "0900000000",
            TotalAmount = 100_000m,
            Status = orderStatus,
            CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5),
            PaidAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            RowVersion = [1]
        };
        var item = new OrderItem
        {
            OrderId = order.Id,
            TicketTypeId = Guid.NewGuid(),
            TicketTypeName = "Standard",
            UnitPrice = 100_000m,
            Quantity = 1
        };
        order.Items.Add(item);
        dbContext.Orders.Add(order);
        var ticket = new Ticket
        {
            OrderItemId = item.Id,
            TicketCode = ticketCode,
            QrTokenHash = Convert.ToHexStringLower(
                SHA256.HashData(Encoding.UTF8.GetBytes(qrToken))),
            Status = ticketStatus,
            IssuedAt = DateTimeOffset.UtcNow,
            RowVersion = [1]
        };
        dbContext.Tickets.Add(ticket);
        await dbContext.SaveChangesAsync();
        return new(ticket.Id, qrToken, ticketCode);
    }

    public Task<HttpResponseMessage> AssignAsync(
        string token,
        Guid eventId,
        string staffEmail,
        string? note = null) =>
        SendAsync(
            HttpMethod.Post,
            $"/api/events/{eventId}/staff",
            token,
            new { staffEmail, note });

    public Task<HttpResponseMessage> ValidateAsync(string token, Guid eventId, string qrToken) =>
        SendAsync(
            HttpMethod.Post,
            $"/api/events/{eventId}/check-in/validate",
            token,
            new { qrToken });

    public Task<HttpResponseMessage> CheckInAsync(string token, Guid eventId, string qrToken) =>
        SendAsync(
            HttpMethod.Post,
            $"/api/events/{eventId}/check-in",
            token,
            new { qrToken, gateName = "Cổng A" });

    /// <summary>UC21 2A: nhập mã vé thủ công khi QR không đọc được.</summary>
    public Task<HttpResponseMessage> ValidateByCodeAsync(string token, Guid eventId, string ticketCode) =>
        SendAsync(
            HttpMethod.Post,
            $"/api/events/{eventId}/check-in/validate",
            token,
            new { ticketCode });

    public Task<HttpResponseMessage> CheckInByCodeAsync(string token, Guid eventId, string ticketCode) =>
        SendAsync(
            HttpMethod.Post,
            $"/api/events/{eventId}/check-in",
            token,
            new { ticketCode, gateName = "Cổng A" });

    public Task<HttpResponseMessage> StatsAsync(string token, Guid eventId) =>
        SendAsync(HttpMethod.Get, $"/api/events/{eventId}/check-in/stats", token);

    public async Task UpdateEventAsync(Guid eventId, Action<Event> change)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var evt = await dbContext.Events.SingleAsync(x => x.Id == eventId);
        change(evt);
        await dbContext.SaveChangesAsync();
    }

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string token,
        object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = new StringContent(
                JsonSerializer.Serialize(body),
                Encoding.UTF8,
                "application/json");
        }

        return await client.SendAsync(request);
    }

    public static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.False(string.IsNullOrWhiteSpace(text), $"Body rỗng, status {(int)response.StatusCode}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    public static async Task<string?> ErrorCodeAsync(HttpResponseMessage response) =>
        (await ReadJsonAsync(response)).GetProperty("error").GetProperty("code").GetString();
}

/// <summary>Ghi lại các thông báo phân công (UC20 bước 5) thay cho email thật.</summary>
internal sealed class CapturingEventStaffNotifier : IEventStaffNotifier
{
    private readonly List<EventStaffAssignedNotification> _sent = [];

    public IReadOnlyList<EventStaffAssignedNotification> Sent
    {
        get
        {
            lock (_sent)
            {
                return _sent.ToList();
            }
        }
    }

    public Task NotifyAssignedAsync(
        EventStaffAssignedNotification notification,
        CancellationToken cancellationToken = default)
    {
        lock (_sent)
        {
            _sent.Add(notification);
        }

        return Task.CompletedTask;
    }
}
