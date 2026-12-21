using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Application.Events;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Authentication;
using EventGO.Infrastructure.Events;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EventGO.Tests;

public sealed class EventChangeNotificationTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private static readonly Guid MusicCategoryId = Guid.Parse("0d6f2a1e-6c1b-4b1e-9a51-1f0a8d6e3b01");

    private readonly AuthApiFactory _baseFactory = new();
    private readonly CapturingEventChangeNotifier _changeNotifier = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = _baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEventApprovalNotifier>();
                services.AddSingleton<IEventApprovalNotifier>(new CapturingEventApprovalNotifier());
                services.RemoveAll<IEventChangeNotifier>();
                services.AddSingleton<IEventChangeNotifier>(_changeNotifier);
            }));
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
    public async Task Update_with_important_changes_notifies_buyers_with_old_and_new_values()
    {
        var (ownerToken, ownerId) = await CreateUserAsync("owner", SystemRoles.Organizer);
        var (_, buyerId) = await CreateUserAsync("buyer");
        var (eventId, startsAt, endsAt) = await SeedEventAsync(ownerId, EventStatus.Published);
        await SeedOrderAsync(eventId, buyerId, "buyer@eventgo.test", OrderStatus.Paid);

        var newStart = startsAt.AddDays(1);
        var newEnd = endsAt.AddDays(1);
        var response = await SendJsonAsync(
            HttpMethod.Put,
            $"/api/events/{eventId}",
            ownerToken,
            new
            {
                title = "Sự kiện đã đổi tên",
                description = "Mô tả mới",
                categoryId = MusicCategoryId,
                venueName = "Sân vận động Mỹ Đình",
                address = "1 Lê Đức Thọ",
                city = "Hà Nội",
                startsAt = newStart,
                endsAt = newEnd
            });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var notified = Assert.Single(_changeNotifier.Updated);
        Assert.Equal(eventId, notified.EventId);
        Assert.Equal("Sự kiện gốc", notified.Previous.Title);
        Assert.Equal("Sự kiện đã đổi tên", notified.Current.Title);
        Assert.Equal("Nhà hát Lớn", notified.Previous.VenueName);
        Assert.Equal("Sân vận động Mỹ Đình", notified.Current.VenueName);
        Assert.Equal(startsAt, notified.Previous.StartsAt);
        Assert.Equal(newStart, notified.Current.StartsAt);
        Assert.Contains(nameof(Event.Title), notified.ChangedFields);
        Assert.Contains(nameof(Event.StartsAt), notified.ChangedFields);
        Assert.Contains(nameof(Event.EndsAt), notified.ChangedFields);
        Assert.Contains(nameof(Event.VenueName), notified.ChangedFields);
        Assert.Contains(nameof(Event.Address), notified.ChangedFields);
    }

    [Fact]
    public async Task Update_does_not_notify_when_no_paid_orders_or_only_description_changed_or_validation_fails()
    {
        var (ownerToken, ownerId) = await CreateUserAsync("owner", SystemRoles.Organizer);
        var (_, buyerId) = await CreateUserAsync("buyer");

        // 1. Có thay đổi quan trọng nhưng chưa có đơn Paid -> không gửi.
        var (eventNoPaid, startsNoPaid, endsNoPaid) = await SeedEventAsync(ownerId, EventStatus.Published);
        await SeedOrderAsync(eventNoPaid, buyerId, "pending@eventgo.test", OrderStatus.PendingPayment);
        var noPaidResp = await SendJsonAsync(
            HttpMethod.Put,
            $"/api/events/{eventNoPaid}",
            ownerToken,
            new
            {
                title = "Đổi tên khi chưa ai mua",
                description = "Mô tả",
                categoryId = MusicCategoryId,
                venueName = "Nhà hát Lớn",
                address = "1 Tràng Tiền",
                city = "Hà Nội",
                startsAt = startsNoPaid,
                endsAt = endsNoPaid
            });
        Assert.Equal(HttpStatusCode.OK, noPaidResp.StatusCode);
        Assert.Empty(_changeNotifier.Updated);

        // 2. Có đơn Paid nhưng chỉ sửa mô tả -> không gửi.
        var (eventWithPaid, startsPaid, endsPaid) = await SeedEventAsync(ownerId, EventStatus.Published);
        await SeedOrderAsync(eventWithPaid, buyerId, "paid@eventgo.test", OrderStatus.Paid);
        var descOnlyResp = await SendJsonAsync(
            HttpMethod.Put,
            $"/api/events/{eventWithPaid}",
            ownerToken,
            new
            {
                title = "Sự kiện gốc",
                description = "Chỉ đổi mô tả",
                categoryId = MusicCategoryId,
                venueName = "Nhà hát Lớn",
                address = "1 Tràng Tiền",
                city = "Hà Nội",
                startsAt = startsPaid,
                endsAt = endsPaid
            });
        Assert.Equal(HttpStatusCode.OK, descOnlyResp.StatusCode);
        Assert.Empty(_changeNotifier.Updated);

        // 3. Cập nhật lỗi (endsAt <= startsAt) -> không gửi.
        var invalidResp = await SendJsonAsync(
            HttpMethod.Put,
            $"/api/events/{eventWithPaid}",
            ownerToken,
            new
            {
                title = "Tên mới nhưng ngày lỗi",
                description = "Mô tả",
                categoryId = MusicCategoryId,
                venueName = "Nhà hát Lớn",
                address = "1 Tràng Tiền",
                city = "Hà Nội",
                startsAt = endsPaid,
                endsAt = startsPaid
            });
        Assert.Equal(HttpStatusCode.BadRequest, invalidResp.StatusCode);
        Assert.Empty(_changeNotifier.Updated);
    }

    [Fact]
    public async Task Cancel_notifies_buyers_with_reason_only_when_paid_orders_exist()
    {
        var (ownerToken, ownerId) = await CreateUserAsync("owner", SystemRoles.Organizer);
        var (_, buyerId) = await CreateUserAsync("buyer");

        // 1. Không có đơn Paid -> không gọi notifier.
        var (eventNoPaid, _, _) = await SeedEventAsync(ownerId, EventStatus.Published);
        var cancelNoPaid = await SendJsonAsync(
            HttpMethod.Post,
            $"/api/events/{eventNoPaid}/cancel",
            ownerToken,
            new { reason = "Thay đổi kế hoạch" });
        Assert.Equal(HttpStatusCode.OK, cancelNoPaid.StatusCode);
        Assert.Empty(_changeNotifier.Cancelled);

        // 2. Có đơn Paid (SoldQuantity = 0 để test hook trước khi FR21 mở khóa) -> gọi notifier đúng lý do.
        var (eventWithPaid, _, _) = await SeedEventAsync(ownerId, EventStatus.Published);
        await SeedOrderAsync(eventWithPaid, buyerId, "paid@eventgo.test", OrderStatus.Paid);
        var cancelWithPaid = await SendJsonAsync(
            HttpMethod.Post,
            $"/api/events/{eventWithPaid}/cancel",
            ownerToken,
            new { reason = "Thời tiết xấu bất khả kháng" });
        Assert.Equal(HttpStatusCode.OK, cancelWithPaid.StatusCode);

        var notified = Assert.Single(_changeNotifier.Cancelled);
        Assert.Equal(eventWithPaid, notified.EventId);
        Assert.Equal("Sự kiện gốc", notified.Title);
        Assert.Equal("Thời tiết xấu bất khả kháng", notified.Reason);
    }

    [Fact]
    public async Task Notifier_failure_does_not_fail_update_or_cancel_requests()
    {
        _changeNotifier.ThrowOnSend = new InvalidOperationException("SMTP down");

        var (ownerToken, ownerId) = await CreateUserAsync("owner", SystemRoles.Organizer);
        var (_, buyerId) = await CreateUserAsync("buyer");
        var (eventId, startsAt, endsAt) = await SeedEventAsync(ownerId, EventStatus.Published);
        await SeedOrderAsync(eventId, buyerId, "paid@eventgo.test", OrderStatus.Paid);

        var updateResp = await SendJsonAsync(
            HttpMethod.Put,
            $"/api/events/{eventId}",
            ownerToken,
            new
            {
                title = "Sự kiện đổi tên",
                description = "Mô tả",
                categoryId = MusicCategoryId,
                venueName = "Nhà hát Lớn",
                address = "1 Tràng Tiền",
                city = "Hà Nội",
                startsAt,
                endsAt
            });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        var cancelResp = await SendJsonAsync(
            HttpMethod.Post,
            $"/api/events/{eventId}/cancel",
            ownerToken,
            new { reason = "Hủy khẩn cấp" });
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
    }

    [Fact]
    public async Task Smtp_event_change_notifier_deduplicates_paid_emails_and_skips_when_smtp_not_configured()
    {
        var (_, ownerId) = await CreateUserAsync("owner");
        var (_, buyer1Id) = await CreateUserAsync("buyer1");
        var (_, buyer2Id) = await CreateUserAsync("buyer2");
        var (eventId, startsAt, endsAt) = await SeedEventAsync(ownerId, EventStatus.Published);

        await SeedOrderAsync(eventId, buyer1Id, "Alice@EventGo.test", OrderStatus.Paid);
        await SeedOrderAsync(eventId, buyer1Id, "alice@eventgo.test", OrderStatus.Paid);
        await SeedOrderAsync(eventId, buyer2Id, "bob@eventgo.test", OrderStatus.Paid);
        await SeedOrderAsync(eventId, buyer2Id, "unpaid@eventgo.test", OrderStatus.PendingPayment);
        await SeedOrderAsync(eventId, buyer2Id, "refunded@eventgo.test", OrderStatus.Refunded);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var notifier = new SmtpEventChangeNotifier(
            db,
            Options.Create(new PasswordResetEmailOptions()),
            NullLogger<SmtpEventChangeNotifier>.Instance);

        var recipients = await notifier.GetDistinctBuyerEmailsAsync(eventId, CancellationToken.None);
        Assert.Equal(2, recipients.Count);
        Assert.Contains(recipients, e => string.Equals(e, "alice@eventgo.test", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(recipients, e => string.Equals(e, "bob@eventgo.test", StringComparison.OrdinalIgnoreCase));

        var ex = await Record.ExceptionAsync(() =>
            notifier.NotifyEventCancelledAsync(new EventCancelledNotification(
                eventId, "Sự kiện gốc", startsAt, endsAt, "Nhà hát Lớn", "1 Tràng Tiền", "Hà Nội", "Lý do")));
        Assert.Null(ex);
    }

    private async Task<(string Token, Guid UserId)> CreateUserAsync(
        string prefix,
        string? extraRole = null)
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

        if (!string.IsNullOrWhiteSpace(extraRole))
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            var addRole = await userManager.AddToRoleAsync(user!, extraRole);
            Assert.True(addRole.Succeeded);
        }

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

    private async Task<(Guid EventId, DateTimeOffset StartsAt, DateTimeOffset EndsAt)> SeedEventAsync(
        Guid ownerId,
        EventStatus status)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var now = DateTimeOffset.UtcNow;
        var startsAt = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero).AddDays(5);
        var endsAt = startsAt.AddHours(3);

        var org = new Organization { Name = "Change Notify Org", IsActive = true };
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
            Title = "Sự kiện gốc",
            Slug = $"evt-{Guid.NewGuid():N}",
            Description = "Mô tả gốc",
            VenueName = "Nhà hát Lớn",
            Address = "1 Tràng Tiền",
            City = "Hà Nội",
            StartsAt = startsAt,
            EndsAt = endsAt,
            Status = status,
            PublishedAt = status == EventStatus.Published ? now : null,
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        db.Events.Add(evt);
        db.TicketTypes.Add(new TicketType
        {
            EventId = evt.Id,
            Name = "Standard",
            Description = "Vé thường",
            Price = 100_000m,
            Currency = "VND",
            TotalQuantity = 50,
            MaxQuantityPerOrder = 4,
            SaleStartsAt = now.AddDays(-1),
            SaleEndsAt = startsAt.AddHours(-1),
            IsActive = true,
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        });

        await db.SaveChangesAsync();
        return (evt.Id, startsAt, endsAt);
    }

    private async Task SeedOrderAsync(
        Guid eventId,
        Guid userId,
        string customerEmail,
        OrderStatus status)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var now = DateTimeOffset.UtcNow;

        var reservation = new Reservation
        {
            EventId = eventId,
            UserId = userId,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Status = status == OrderStatus.Paid ? ReservationStatus.Converted : ReservationStatus.Active,
            CreatedAt = now.AddMinutes(-10),
            ExpiresAt = now.AddMinutes(10),
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        db.Reservations.Add(reservation);

        db.Orders.Add(new Order
        {
            OrderCode = $"EGO-{Guid.NewGuid():N}",
            UserId = userId,
            EventId = eventId,
            ReservationId = reservation.Id,
            CustomerName = "Buyer",
            CustomerEmail = customerEmail,
            CustomerPhone = "0901234567",
            TotalAmount = 100_000m,
            Currency = "VND",
            Status = status,
            CreatedAt = now.AddMinutes(-10),
            ExpiresAt = now.AddMinutes(10),
            PaidAt = status == OrderStatus.Paid ? now : null,
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        });

        await db.SaveChangesAsync();
    }

    private async Task<HttpResponseMessage> SendJsonAsync(
        HttpMethod method,
        string path,
        string token,
        object body)
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    private sealed class CapturingEventChangeNotifier : IEventChangeNotifier
    {
        public ConcurrentQueue<EventCancelledNotification> Cancelled { get; } = new();
        public ConcurrentQueue<EventUpdatedNotification> Updated { get; } = new();
        public Exception? ThrowOnSend { get; set; }

        public Task NotifyEventCancelledAsync(
            EventCancelledNotification notification,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSend is not null)
            {
                throw ThrowOnSend;
            }

            Cancelled.Enqueue(notification);
            return Task.CompletedTask;
        }

        public Task NotifyEventUpdatedAsync(
            EventUpdatedNotification notification,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSend is not null)
            {
                throw ThrowOnSend;
            }

            Updated.Enqueue(notification);
            return Task.CompletedTask;
        }
    }
}
