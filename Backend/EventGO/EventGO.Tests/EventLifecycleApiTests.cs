using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Application.Events;
using EventGO.Application.Reservations;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// Luồng Draft → PendingApproval → Approved → Published / Rejected / Cancelled,
/// phạm vi tổ chức và tìm kiếm công khai. Đồng thời kiểm tra JSON giữ đúng
/// chuẩn hiện có: DTO không bọc, mảng thuần, lỗi { message, errors? },
/// validation là ValidationProblemDetails.
/// </summary>
public sealed class EventLifecycleApiTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private static readonly Guid MusicCategoryId = Guid.Parse("0d6f2a1e-6c1b-4b1e-9a51-1f0a8d6e3b01");

    private static readonly string[] ProblemKeys = ["errors", "status", "title", "traceId", "type"];

    private readonly AuthApiFactory _baseFactory = new();
    private readonly CapturingEventApprovalNotifier _notifier = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = _baseFactory.WithWebHostBuilder(builder =>
        {
            // Cần cho các test đặt vé (POST /api/reservations).
            builder.UseSetting("Reservation:Duration", "00:10:00");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEventApprovalNotifier>();
                services.AddSingleton<IEventApprovalNotifier>(_notifier);
                // SQLite không có stored procedure giữ chỗ của SQL Server.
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
    public async Task Full_lifecycle_draft_submit_reject_resubmit_approve_publish_cancel()
    {
        var org = await CreateOrganizationAsync();
        var (adminToken, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);

        // Tạo nháp chưa có loại vé: được, không báo Admin.
        var created = await SendAsync(HttpMethod.Post, $"/api/organizations/{org.Id}/events",
            org.OwnerToken, EventBody("Đêm nhạc mùa thu", withTickets: false));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("application/json", created.Content.Headers.ContentType?.MediaType);
        var draft = await ReadJsonAsync(created);
        Assert.Equal("Draft", draft.GetProperty("status").GetString());
        Assert.Equal(org.Id, draft.GetProperty("organizationId").GetGuid());
        Assert.Equal(0, draft.GetProperty("ticketTypes").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("publishedAt").ValueKind);
        Assert.Empty(_notifier.Notifications);
        var eventId = draft.GetProperty("id").GetGuid();
        var slug = draft.GetProperty("slug").GetString()!;

        // Nháp: người ngoài không thấy, Owner xem trước được.
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/events/{slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/api/events/{slug}", org.OwnerToken)).StatusCode);

        // Gửi duyệt khi chưa có loại vé → 400 { message, errors }.
        var noTickets = await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/submit", org.OwnerToken);
        await AssertMessageAsync(noTickets, HttpStatusCode.BadRequest, withErrors: true);

        // Chưa duyệt thì không xuất bản được.
        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/publish", org.OwnerToken),
            HttpStatusCode.Conflict);

        // Manager sửa nháp, thêm loại vé.
        var updated = await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.ManagerToken,
            EventBody("Đêm nhạc mùa thu 2026"));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var updatedBody = await ReadJsonAsync(updated);
        Assert.Equal("Draft", updatedBody.GetProperty("status").GetString());
        Assert.Equal(2, updatedBody.GetProperty("ticketTypes").GetArrayLength());

        // ticketTypes = null: giữ nguyên loại vé.
        var keepTickets = await ReadJsonAsync(await SendAsync(HttpMethod.Put, $"/api/events/{eventId}",
            org.OwnerToken, EventBody("Đêm nhạc mùa thu 2026", withTickets: false)));
        Assert.Equal(2, keepTickets.GetProperty("ticketTypes").GetArrayLength());

        var submitted = await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/submit", org.OwnerToken);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        Assert.Equal("PendingApproval", (await ReadJsonAsync(submitted)).GetProperty("status").GetString());
        Assert.False(Assert.Single(_notifier.Notifications).IsResubmission);

        // Đang chờ duyệt: không sửa, không gửi lại (hủy thì được, UC16 — xem
        // Pending_or_rejected_event_can_be_cancelled).
        await AssertMessageAsync(
            await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.OwnerToken, EventBody("Đổi")),
            HttpStatusCode.Conflict);
        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/submit", org.OwnerToken),
            HttpStatusCode.Conflict);

        // Admin thấy trong hàng chờ ở route mới.
        var pending = await ReadJsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/events", adminToken));
        Assert.Equal(eventId, Assert.Single(pending.EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(1, (await ReadJsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/events/pending-count", adminToken)))
            .GetProperty("count").GetInt32());

        // Tổ chức không gọi được API duyệt.
        var forbidden = await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/approve", org.OwnerToken, new { });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        // NFR16: 403 do policy có body giải thích lý do.
        Assert.Equal("FORBIDDEN", (await ReadJsonAsync(forbidden)).GetProperty("error").GetProperty("code").GetString());

        // Từ chối → sửa → gửi lại (báo Admin là gửi lại).
        var rejected = await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/reject", adminToken,
            new { note = "Bổ sung địa chỉ chi tiết." });
        Assert.Equal("Rejected", (await ReadJsonAsync(rejected)).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.OwnerToken,
            EventBody("Đêm nhạc mùa thu 2026", address: "1 Tràng Tiền, Hoàn Kiếm"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/submit", org.OwnerToken)).StatusCode);
        Assert.True(_notifier.Notifications.Last().IsResubmission);

        var approved = await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/approve", adminToken, new { note = "OK" });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var approvedBody = await ReadJsonAsync(approved);
        // BR01: duyệt là xuất bản ngay.
        Assert.Equal("Published", approvedBody.GetProperty("status").GetString());
        Assert.Equal("OK", approvedBody.GetProperty("lastReviewNote").GetString());
        Assert.NotEqual(JsonValueKind.Null, approvedBody.GetProperty("publishedAt").ValueKind);

        // Staff không gọi được xuất bản; Owner gọi lại thì sai trạng thái.
        // BR13: Staff chưa là Ban tổ chức nên bị chặn ngay ở policy.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/publish", org.StaffToken)).StatusCode);
        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/publish", org.OwnerToken),
            HttpStatusCode.Conflict);

        // Công khai theo slug và theo id, không lộ thông tin quản trị.
        var publicBySlug = await _client.GetAsync($"/api/events/{slug}");
        Assert.Equal(HttpStatusCode.OK, publicBySlug.StatusCode);
        var publicJson = await ReadJsonAsync(publicBySlug);
        Assert.Equal(PublicEventKeys.Order(), KeysOf(publicJson));
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"/api/events/{eventId}")).StatusCode);

        // Hủy (chưa có vé bán) → ẩn khỏi công khai.
        var cancelled = await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/cancel", org.OwnerToken,
            new { reason = "Đổi lịch nghệ sĩ." });
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal("Cancelled", (await ReadJsonAsync(cancelled)).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/events/{slug}")).StatusCode);

        // Đã hủy là trạng thái cuối.
        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/publish", org.OwnerToken),
            HttpStatusCode.Conflict);

        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var history = (await dbContext.EventApprovalHistories.Where(x => x.EventId == eventId).ToListAsync())
            .OrderBy(x => x.CreatedAt)
            .Select(x => (x.FromStatus, x.ToStatus))
            .ToList();
        Assert.Equal(
            [
                (EventStatus.Draft, EventStatus.PendingApproval),
                (EventStatus.PendingApproval, EventStatus.Rejected),
                (EventStatus.Rejected, EventStatus.PendingApproval),
                (EventStatus.PendingApproval, EventStatus.Published),
                (EventStatus.Published, EventStatus.Cancelled)
            ],
            history);
    }

    // FR19: BTC tạm dừng thì sự kiện ẩn khỏi công khai và không đặt vé được.
    [Fact]
    public async Task Pause_hides_event_and_blocks_reservation()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đêm nhạc tạm dừng", EventStatus.Published);
        var (slug, ticketTypeId) = await GetSlugAndTicketTypeAsync(eventId);
        var (buyerToken, _) = await CreateUserAsync("buyer");

        var paused = await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/pause", org.ManagerToken);

        Assert.Equal(HttpStatusCode.OK, paused.StatusCode);
        Assert.Equal("Paused", (await ReadJsonAsync(paused)).GetProperty("status").GetString());
        Assert.Equal(0, (await ReadJsonAsync(await _client.GetAsync("/api/events"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/events/{slug}")).StatusCode);
        var reserve = await ReserveAsync(buyerToken, eventId, ticketTypeId);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reserve.StatusCode);
        Assert.Contains("EVENT_NOT_SALEABLE", await reserve.Content.ReadAsStringAsync());

        // Đang tạm dừng vẫn chỉnh hạng vé được (như khi đã xuất bản).
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Patch,
            $"/api/ticket-types/{ticketTypeId}/status", org.OwnerToken, new { isActive = true })).StatusCode);
    }

    [Fact]
    public async Task Resume_republishes_event()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đêm nhạc mở lại", EventStatus.Published);
        var (_, ticketTypeId) = await GetSlugAndTicketTypeAsync(eventId);
        var (buyerToken, _) = await CreateUserAsync("buyer");
        Assert.Equal(HttpStatusCode.OK,
            (await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/pause", org.OwnerToken)).StatusCode);

        var resumed = await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/resume", org.OwnerToken);

        Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        Assert.Equal("Published", (await ReadJsonAsync(resumed)).GetProperty("status").GetString());
        Assert.Equal(1, (await ReadJsonAsync(await _client.GetAsync("/api/events"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.Created, (await ReserveAsync(buyerToken, eventId, ticketTypeId)).StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var history = (await db.EventApprovalHistories.Where(x => x.EventId == eventId).ToListAsync())
            .OrderBy(x => x.CreatedAt)
            .Select(x => (x.FromStatus, x.ToStatus))
            .ToList();
        Assert.Equal(
            [(EventStatus.Published, EventStatus.Paused), (EventStatus.Paused, EventStatus.Published)],
            history);
    }

    [Fact]
    public async Task Pause_requires_published_and_resume_requires_paused()
    {
        var org = await CreateOrganizationAsync();
        var draftId = await CreateDraftAsync(org);
        var publishedId = await SeedEventAsync(org.Id, org.OwnerId, "Đang bán", EventStatus.Published);

        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/events/{draftId}/pause", org.OwnerToken),
            HttpStatusCode.Conflict);
        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/events/{publishedId}/resume", org.OwnerToken),
            HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Customer_and_staff_cannot_pause()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đang bán", EventStatus.Published);
        var (outsiderToken, _) = await CreateUserAsync("outsider", SystemRoles.Organizer);

        // Cùng cách trả lỗi với /cancel: BTC khác 404, Staff (chưa là BTC, BR13) 403.
        Assert.Equal(
            (await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/cancel", outsiderToken)).StatusCode,
            (await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/pause", outsiderToken)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/pause", org.StaffToken)).StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(EventStatus.Published, (await db.Events.SingleAsync(x => x.Id == eventId)).Status);
    }

    // FR17: sửa mô tả, ảnh của sự kiện đã xuất bản thì vẫn công khai.
    [Fact]
    public async Task Editing_description_keeps_published()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đêm nhạc", EventStatus.Published);
        var body = await CurrentBodyAsync(eventId);
        body["description"] = "<p>Mô tả mới, thêm thông tin chỗ gửi xe.</p>";

        var updated = await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.OwnerToken, body);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var json = await ReadJsonAsync(updated);
        Assert.Equal("Published", json.GetProperty("status").GetString());
        Assert.Equal("<p>Mô tả mới, thêm thông tin chỗ gửi xe.</p>", json.GetProperty("description").GetString());
        Assert.Equal(1, (await ReadJsonAsync(await _client.GetAsync("/api/events"))).GetArrayLength());
        Assert.Empty(_notifier.Notifications);
    }

    // FR17, BR02: sửa thời gian (thông tin quan trọng) thì về Chờ duyệt, ngừng bán,
    // nhưng vé đã bán vẫn check-in được.
    [Fact]
    public async Task Editing_time_sends_back_to_pending_and_keeps_sold_tickets_valid()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đêm nhạc", EventStatus.Published);
        var (_, ticketTypeId) = await GetSlugAndTicketTypeAsync(eventId);
        const string qrToken = "qr-sold-before-edit";
        await SeedPaidTicketAsync(eventId, ticketTypeId, org.OwnerId, qrToken);
        var (buyerToken, _) = await CreateUserAsync("buyer");
        var body = await CurrentBodyAsync(eventId);
        body["startsAt"] = ((DateTimeOffset)body["startsAt"]!).AddHours(-1);

        var updated = await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.ManagerToken, body);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("PendingApproval", (await ReadJsonAsync(updated)).GetProperty("status").GetString());
        Assert.Equal(0, (await ReadJsonAsync(await _client.GetAsync("/api/events"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ReserveAsync(buyerToken, eventId, ticketTypeId)).StatusCode);
        var notification = Assert.Single(_notifier.Notifications);
        Assert.True(notification.IsResubmission);

        // UC20: sự kiện đã từng được duyệt vẫn phân công được khi đang chờ duyệt lại.
        var (staffToken, staffEmail) = await CreateUserAsync("checkin", SystemRoles.CheckInStaff);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/staff",
            org.OwnerToken, new { staffEmail })).StatusCode);
        // Đưa giờ bắt đầu vào khung check-in (2 giờ trước giờ bắt đầu) để quét thử vé đã bán.
        await using (var timing = _factory.Services.CreateAsyncScope())
        {
            var timingDb = timing.ServiceProvider.GetRequiredService<EventGoDbContext>();
            var evt = await timingDb.Events.SingleAsync(x => x.Id == eventId);
            evt.StartsAt = DateTimeOffset.UtcNow.AddHours(1);
            evt.EndsAt = evt.StartsAt.AddHours(3);
            await timingDb.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/check-in",
            staffToken, new { qrToken, gateName = "Cổng A" })).StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var history = Assert.Single(await db.EventApprovalHistories.Where(x => x.EventId == eventId).ToListAsync());
        Assert.Equal((EventStatus.Published, EventStatus.PendingApproval), (history.FromStatus, history.ToStatus));
        Assert.Equal("BTC sửa thông tin quan trọng, chờ duyệt lại.", history.Note);
    }

    [Theory]
    [InlineData("title")]
    [InlineData("venueName")]
    [InlineData("address")]
    [InlineData("city")]
    [InlineData("endsAt")]
    [InlineData("categoryId")]
    public async Task Editing_any_key_field_of_paused_event_sends_back_to_pending(string field)
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đêm nhạc", EventStatus.Paused);
        var categories = await ReadJsonAsync(await _client.GetAsync("/api/event-categories"));
        var body = await CurrentBodyAsync(eventId);
        body[field] = field switch
        {
            "endsAt" => ((DateTimeOffset)body["endsAt"]!).AddHours(1),
            "categoryId" => categories.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).First(x => x != MusicCategoryId),
            _ => body[field] + " (sửa)"
        };

        var updated = await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.OwnerToken, body);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("PendingApproval", (await ReadJsonAsync(updated)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Reapproval_restores_published_and_keeps_published_at()
    {
        var org = await CreateOrganizationAsync();
        var (adminToken, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đêm nhạc", EventStatus.Published);
        DateTimeOffset firstPublishedAt;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            firstPublishedAt = (await db.Events.SingleAsync(x => x.Id == eventId)).PublishedAt!.Value;
        }
        var body = await CurrentBodyAsync(eventId);
        body["title"] = "Đêm nhạc (đổi tên)";
        Assert.Equal(HttpStatusCode.OK,
            (await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.OwnerToken, body)).StatusCode);

        var approved = await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/approve", adminToken, new { });

        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var json = await ReadJsonAsync(approved);
        Assert.Equal("Published", json.GetProperty("status").GetString());
        Assert.Equal(firstPublishedAt, json.GetProperty("publishedAt").GetDateTimeOffset());
    }

    // Hạng vé của sự kiện đã xuất bản có API riêng (kiểm tra số đã bán, FR23).
    [Fact]
    public async Task Ticket_types_in_update_of_published_event_return_400()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đêm nhạc", EventStatus.Published);
        var body = await CurrentBodyAsync(eventId);
        body["ticketTypes"] = new[]
        {
            new
            {
                name = "VIP",
                price = 500_000m,
                totalQuantity = 10,
                maxQuantityPerOrder = 2,
                saleStartsAt = DateTimeOffset.UtcNow,
                saleEndsAt = (DateTimeOffset)body["startsAt"]!
            }
        };

        var updated = await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.OwnerToken, body);

        Assert.Equal(HttpStatusCode.BadRequest, updated.StatusCode);
        var json = await ReadJsonAsync(updated);
        Assert.Equal("TICKET_TYPES_LOCKED", json.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("Sự kiện đã xuất bản: chỉnh hạng vé qua API hạng vé.", json.GetProperty("message").GetString());
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(1, await db.TicketTypes.CountAsync(x => x.EventId == eventId));
    }

    // BR01: chỉ Admin duyệt mới xuất bản; BTC không tự xuất bản sự kiện đang chờ duyệt
    // (kể cả sau khi sửa thông tin quan trọng) hay sự kiện đang tạm dừng.
    [Theory]
    [InlineData(EventStatus.PendingApproval)]
    [InlineData(EventStatus.Paused)]
    public async Task Organizer_cannot_publish_unless_event_is_approved(EventStatus status)
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đêm nhạc", status);

        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/publish", org.OwnerToken),
            HttpStatusCode.Conflict);

        Assert.Equal(0, (await ReadJsonAsync(await _client.GetAsync("/api/events"))).GetArrayLength());
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(status, (await db.Events.SingleAsync(x => x.Id == eventId)).Status);
    }

    // Gửi duyệt chỉ dành cho Nháp/Bị từ chối; sự kiện đang bán chỉ về Chờ duyệt khi sửa thông tin quan trọng.
    [Theory]
    [InlineData(EventStatus.Published)]
    [InlineData(EventStatus.Paused)]
    public async Task Organizer_cannot_submit_published_or_paused_event(EventStatus status)
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đêm nhạc", status);

        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/submit", org.OwnerToken),
            HttpStatusCode.Conflict);

        Assert.Empty(_notifier.Notifications);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(status, (await db.Events.SingleAsync(x => x.Id == eventId)).Status);
    }

    // Sự kiện từng xuất bản rồi bị từ chối sau khi sửa vẫn có thể đã bán vé:
    // không thay toàn bộ hạng vé qua PUT.
    [Fact]
    public async Task Ticket_types_in_update_of_rejected_event_that_was_published_return_400()
    {
        var org = await CreateOrganizationAsync();
        var (adminToken, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đêm nhạc", EventStatus.Published);
        var (_, ticketTypeId) = await GetSlugAndTicketTypeAsync(eventId);
        await SeedPaidTicketAsync(eventId, ticketTypeId, org.OwnerId, "qr-sold-before-reject");
        var body = await CurrentBodyAsync(eventId);
        body["title"] = "Đêm nhạc (đổi tên)";
        Assert.Equal(HttpStatusCode.OK,
            (await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.OwnerToken, body)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/reject",
            adminToken, new { note = "Tên mới không phù hợp." })).StatusCode);
        body["ticketTypes"] = new[]
        {
            new
            {
                name = "VIP",
                price = 500_000m,
                totalQuantity = 10,
                maxQuantityPerOrder = 2,
                saleStartsAt = DateTimeOffset.UtcNow,
                saleEndsAt = (DateTimeOffset)body["startsAt"]!
            }
        };

        var updated = await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.OwnerToken, body);

        Assert.Equal(HttpStatusCode.BadRequest, updated.StatusCode);
        Assert.Equal("TICKET_TYPES_LOCKED",
            (await ReadJsonAsync(updated)).GetProperty("error").GetProperty("code").GetString());
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(ticketTypeId, (await db.TicketTypes.SingleAsync(x => x.EventId == eventId)).Id);
    }

    // FR67: sự kiện Admin đã ẩn chỉ còn đường Hủy; BTC không xóa được để mất lý do ẩn.
    [Fact]
    public async Task Organizer_cannot_delete_hidden_event()
    {
        var org = await CreateOrganizationAsync();
        var (adminToken, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Bị ẩn", EventStatus.Published);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/hide",
            adminToken, new { note = "Vi phạm." })).StatusCode);

        await AssertMessageAsync(
            await SendAsync(HttpMethod.Delete, $"/api/events/{eventId}", org.OwnerToken),
            HttpStatusCode.Conflict);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.True(await db.Events.AnyAsync(x => x.Id == eventId));
        Assert.Single(await db.EventApprovalHistories.Where(x => x.EventId == eventId).ToListAsync());
    }

    // FR20, BR10: xóa sự kiện chưa phát sinh đặt vé, kèm toàn bộ dữ liệu con.
    [Fact]
    public async Task Delete_event_without_sales_removes_it_and_children()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await CreateDraftAsync(org);
        Assert.Equal(HttpStatusCode.OK,
            (await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/submit", org.OwnerToken)).StatusCode);
        var (_, fanEmail) = await CreateUserAsync("fan");
        var (_, staffEmail) = await CreateUserAsync("checkin", SystemRoles.CheckInStaff);
        await using (var seed = _factory.Services.CreateAsyncScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<EventGoDbContext>();
            var customerId = await db.Users.Where(x => x.Email == fanEmail).Select(x => x.Id).SingleAsync();
            var staffUserId = await db.Users.Where(x => x.Email == staffEmail).Select(x => x.Id).SingleAsync();
            db.SavedEvents.Add(new SavedEvent { UserId = customerId, EventId = eventId });
            db.EventStaffAssignments.Add(new EventStaffAssignment
            {
                EventId = eventId,
                StaffUserId = staffUserId,
                AssignedByUserId = org.OwnerId,
                AssignedAt = DateTimeOffset.UtcNow
            });
            // Lượt quét vé giả (FR46) không phải vé bán: không chặn xóa sự kiện.
            db.CheckInAnomalies.Add(new CheckInAnomaly
            {
                EventId = eventId,
                StaffUserId = staffUserId,
                Kind = CheckInAnomalyKind.UnknownTicket,
                OccurredAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var deleted = await SendAsync(HttpMethod.Delete, $"/api/events/{eventId}", org.ManagerToken);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await using var scope = _factory.Services.CreateAsyncScope();
        var check = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.False(await check.Events.AnyAsync(x => x.Id == eventId));
        Assert.False(await check.TicketTypes.AnyAsync(x => x.EventId == eventId));
        Assert.False(await check.EventApprovalHistories.AnyAsync(x => x.EventId == eventId));
        Assert.False(await check.SavedEvents.AnyAsync(x => x.EventId == eventId));
        Assert.False(await check.EventStaffAssignments.AnyAsync(x => x.EventId == eventId));
        Assert.False(await check.CheckInAnomalies.AnyAsync(x => x.EventId == eventId));
        Assert.Equal(HttpStatusCode.NotFound,
            (await SendAsync(HttpMethod.Delete, $"/api/events/{eventId}", org.OwnerToken)).StatusCode);
    }

    // Giữ chỗ còn hạn chưa phải vé bán (FR20) nhưng có thể thành vé bán bất cứ lúc nào:
    // chưa xóa được, hướng dẫn tạm dừng bán và chờ hết thời gian giữ chỗ.
    [Fact]
    public async Task Delete_event_with_active_hold_returns_409_and_asks_to_wait()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đang có người giữ chỗ", EventStatus.Published);
        var (_, ticketTypeId) = await GetSlugAndTicketTypeAsync(eventId);
        var (buyerToken, _) = await CreateUserAsync("buyer");
        Assert.Equal(HttpStatusCode.Created, (await ReserveAsync(buyerToken, eventId, ticketTypeId)).StatusCode);

        var deleted = await SendAsync(HttpMethod.Delete, $"/api/events/{eventId}", org.OwnerToken);

        Assert.Equal(HttpStatusCode.Conflict, deleted.StatusCode);
        var json = await ReadJsonAsync(deleted);
        Assert.Equal("EVENT_HAS_PENDING_ORDERS", json.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(
            "Đang có khách giữ chỗ hoặc chờ thanh toán. Hãy tạm dừng bán vé và thử lại sau khi hết thời gian giữ chỗ.",
            json.GetProperty("message").GetString());
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.True(await db.Events.AnyAsync(x => x.Id == eventId));
    }

    // FR20, BR10: đã có vé bán (hoặc đã thu tiền) thì từ chối và hướng dẫn hủy sự kiện.
    [Theory]
    [InlineData(OrderStatus.Paid, PaymentStatus.Succeeded)]
    [InlineData(OrderStatus.Expired, PaymentStatus.Succeeded)] // UC08 ngoại lệ 2: đã thu tiền – chưa cấp vé
    [InlineData(OrderStatus.Refunded, PaymentStatus.Refunded)]
    // Giao dịch đã mở mà đơn quá hạn: tiền có thể về muộn (UC08 ngoại lệ 2), phải giữ hồ sơ.
    [InlineData(OrderStatus.PendingPayment, PaymentStatus.Pending)]
    public async Task Delete_event_with_money_received_returns_409_has_sales(OrderStatus orderStatus, PaymentStatus paymentStatus)
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đã bán vé", EventStatus.Published);
        var (_, ticketTypeId) = await GetSlugAndTicketTypeAsync(eventId);
        await SeedClosedOrderAsync(eventId, ticketTypeId, org.OwnerId, orderStatus, paymentStatus);

        var deleted = await SendAsync(HttpMethod.Delete, $"/api/events/{eventId}", org.OwnerToken);

        Assert.Equal(HttpStatusCode.Conflict, deleted.StatusCode);
        var json = await ReadJsonAsync(deleted);
        Assert.Equal("EVENT_HAS_SALES", json.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(
            "Sự kiện đã có vé bán hoặc giao dịch thanh toán, không thể xóa. Hãy dùng chức năng Hủy sự kiện.",
            json.GetProperty("message").GetString());
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.True(await db.Events.AnyAsync(x => x.Id == eventId));
    }

    // UC14 3C: chưa có vé bán (chỉ có giữ chỗ/đơn đã hết hạn hoặc đã hủy, không thu tiền)
    // thì xóa được, kèm các giữ chỗ/đơn đó.
    [Theory]
    [InlineData(OrderStatus.Expired, PaymentStatus.Failed)]
    [InlineData(OrderStatus.Cancelled, PaymentStatus.Cancelled)]
    // Hệ thống chưa chuyển đơn sang Expired: đơn chờ thanh toán đã quá hạn, giao dịch thất bại.
    [InlineData(OrderStatus.PendingPayment, PaymentStatus.Failed)]
    public async Task Delete_event_with_only_closed_unpaid_orders_removes_them(OrderStatus orderStatus, PaymentStatus paymentStatus)
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Chưa bán được vé", EventStatus.Published);
        var (_, ticketTypeId) = await GetSlugAndTicketTypeAsync(eventId);
        var orderId = await SeedClosedOrderAsync(eventId, ticketTypeId, org.OwnerId, orderStatus, paymentStatus);

        var deleted = await SendAsync(HttpMethod.Delete, $"/api/events/{eventId}", org.OwnerToken);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.False(await db.Events.AnyAsync(x => x.Id == eventId));
        Assert.False(await db.Reservations.AnyAsync(x => x.EventId == eventId));
        Assert.False(await db.Orders.AnyAsync(x => x.EventId == eventId));
        Assert.False(await db.OrderItems.AnyAsync(x => x.OrderId == orderId));
        Assert.False(await db.Payments.AnyAsync(x => x.OrderId == orderId));
    }

    // UC16: hủy được mọi sự kiện chưa kết thúc và chưa hủy (UC14 3E).
    [Theory]
    [InlineData(EventStatus.PendingApproval)]
    [InlineData(EventStatus.Rejected)]
    public async Task Pending_or_rejected_event_can_be_cancelled(EventStatus status)
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Không tổ chức nữa", status);

        var cancelled = await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/cancel", org.OwnerToken,
            new { reason = "Đổi kế hoạch." });

        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal("Cancelled", (await ReadJsonAsync(cancelled)).GetProperty("status").GetString());
    }

    // UC16 ngoại lệ 1: sự kiện đã kết thúc thì từ chối hủy.
    [Fact]
    public async Task Ended_event_cannot_be_cancelled()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đã diễn ra", EventStatus.Published, startsInDays: -2);

        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/cancel", org.OwnerToken, new { reason = "Muộn." }),
            HttpStatusCode.Conflict);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(EventStatus.Published, (await db.Events.SingleAsync(x => x.Id == eventId)).Status);
    }

    [Fact]
    public async Task Non_manager_cannot_delete()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await CreateDraftAsync(org);
        var (outsiderToken, _) = await CreateUserAsync("outsider", SystemRoles.Organizer);

        // BR13: Staff chưa là Ban tổ chức nên bị chặn ngay ở policy.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await SendAsync(HttpMethod.Delete, $"/api/events/{eventId}", org.StaffToken)).StatusCode);
        await AssertMessageAsync(
            await SendAsync(HttpMethod.Delete, $"/api/events/{eventId}", outsiderToken),
            HttpStatusCode.NotFound);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.True(await db.Events.AnyAsync(x => x.Id == eventId));
    }

    // FR67, UC23 luồng 4B: Admin ẩn sự kiện vi phạm.
    [Fact]
    public async Task Admin_hides_published_event()
    {
        var org = await CreateOrganizationAsync();
        var (adminToken, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Sự kiện vi phạm", EventStatus.Published);
        var (slug, ticketTypeId) = await GetSlugAndTicketTypeAsync(eventId);
        var (buyerToken, _) = await CreateUserAsync("buyer");

        var hidden = await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/hide", adminToken,
            new { note = "Nội dung quảng cáo sai sự thật." });

        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);
        var json = await ReadJsonAsync(hidden);
        Assert.Equal("Hidden", json.GetProperty("event").GetProperty("status").GetString());
        Assert.Equal(0, json.GetProperty("paidOrderCount").GetInt32());
        Assert.Equal(0, (await ReadJsonAsync(await _client.GetAsync("/api/events"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/events/{slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ReserveAsync(buyerToken, eventId, ticketTypeId)).StatusCode);
        var hiddenList = await ReadJsonAsync(await SendAsync(HttpMethod.Get, "/api/admin/events?status=Hidden", adminToken));
        Assert.Equal(eventId, Assert.Single(hiddenList.EnumerateArray()).GetProperty("id").GetGuid());

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var history = Assert.Single(await db.EventApprovalHistories.Where(x => x.EventId == eventId).ToListAsync());
        Assert.Equal((EventStatus.Published, EventStatus.Hidden), (history.FromStatus, history.ToStatus));
        Assert.Equal("Nội dung quảng cáo sai sự thật.", history.Note);
        var audit = Assert.Single(await db.AdminAuditLogs.ToListAsync());
        Assert.Equal("event.hide", audit.Action);
        Assert.Equal(eventId.ToString(), audit.TargetId);
        Assert.Equal("Nội dung quảng cáo sai sự thật.", audit.Reason);
        Assert.Contains("\"status\":\"Published\"", audit.BeforeJson);
        Assert.Contains("\"status\":\"Hidden\"", audit.AfterJson);
    }

    [Fact]
    public async Task Hide_returns_paid_order_count()
    {
        var org = await CreateOrganizationAsync();
        var (adminToken, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đã bán vé", EventStatus.Paused);
        var (_, ticketTypeId) = await GetSlugAndTicketTypeAsync(eventId);
        await SeedPaidTicketAsync(eventId, ticketTypeId, org.OwnerId, "qr-paid-before-hide");

        var hidden = await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/hide", adminToken,
            new { note = "Vi phạm điều khoản." });

        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);
        Assert.Equal(1, (await ReadJsonAsync(hidden)).GetProperty("paidOrderCount").GetInt32());
    }

    [Fact]
    public async Task Hide_requires_note_and_a_public_event()
    {
        var org = await CreateOrganizationAsync();
        var (adminToken, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);
        var publishedId = await SeedEventAsync(org.Id, org.OwnerId, "Đang bán", EventStatus.Published);
        var draftId = await CreateDraftAsync(org);

        var noNote = await SendAsync(HttpMethod.Post, $"/api/admin/events/{publishedId}/hide", adminToken, new { note = " " });
        Assert.Equal(HttpStatusCode.BadRequest, noNote.StatusCode);
        var rejectNoNote = await SendAsync(HttpMethod.Post, $"/api/admin/events/{publishedId}/reject", adminToken, new { note = " " });
        // Cùng thông báo như khi từ chối mà thiếu lý do.
        Assert.Equal(
            (await ReadJsonAsync(rejectNoNote)).GetProperty("errors")[0].GetString(),
            (await ReadJsonAsync(noNote)).GetProperty("errors")[0].GetString());
        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/admin/events/{draftId}/hide", adminToken, new { note = "Vi phạm." }),
            HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Organizer_cannot_resume_or_edit_hidden_event()
    {
        var org = await CreateOrganizationAsync();
        var (adminToken, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Bị ẩn", EventStatus.Published);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/hide",
            adminToken, new { note = "Vi phạm." })).StatusCode);

        foreach (var action in new[] { "resume", "publish", "pause" })
        {
            await AssertMessageAsync(
                await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/{action}", org.OwnerToken),
                HttpStatusCode.Conflict);
        }
        await AssertMessageAsync(
            await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.OwnerToken, await CurrentBodyAsync(eventId)),
            HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Customer_cannot_hide()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đang bán", EventStatus.Published);

        var response = await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/hide", org.OwnerToken,
            new { note = "Tự ẩn." });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // Duyệt là xuất bản ngay, nên phải còn loại vé đang mở như khi xuất bản.
    [Fact]
    public async Task Approve_without_active_ticket_type_returns_400_and_stays_pending()
    {
        var org = await CreateOrganizationAsync();
        var (adminToken, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);
        var eventId = await CreateDraftAsync(org);
        Assert.Equal(HttpStatusCode.OK,
            (await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/submit", org.OwnerToken)).StatusCode);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            await db.TicketTypes.Where(x => x.EventId == eventId)
                .ExecuteUpdateAsync(x => x.SetProperty(t => t.IsActive, false));
        }

        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/approve", adminToken, new { }),
            HttpStatusCode.BadRequest,
            withErrors: true);

        await using var check = _factory.Services.CreateAsyncScope();
        var checkDb = check.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(EventStatus.PendingApproval, (await checkDb.Events.SingleAsync(x => x.Id == eventId)).Status);
    }

    // Dữ liệu cũ: sự kiện đã duyệt theo luồng trước (Approved) vẫn xuất bản được.
    [Fact]
    public async Task Legacy_approved_event_can_still_be_published()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Sự kiện duyệt cũ", EventStatus.Approved);

        var published = await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/publish", org.OwnerToken);

        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Equal("Published", (await ReadJsonAsync(published)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Draft_cannot_be_approved_and_draft_can_be_cancelled()
    {
        var org = await CreateOrganizationAsync();
        var (adminToken, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);
        var eventId = await CreateDraftAsync(org);

        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/admin/events/{eventId}/approve", adminToken, new { }),
            HttpStatusCode.Conflict);

        // Body hủy không bắt buộc.
        var cancelled = await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/cancel", org.OwnerToken);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal("Cancelled", (await ReadJsonAsync(cancelled)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Cancel_is_blocked_after_tickets_are_reserved_or_sold()
    {
        var org = await CreateOrganizationAsync();
        var eventId = await SeedEventAsync(org.Id, org.OwnerId, "Đã bán vé", EventStatus.Published, soldQuantity: 3);

        var response = await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/cancel", org.OwnerToken, new { });
        await AssertMessageAsync(response, HttpStatusCode.Conflict);

        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(EventStatus.Published, (await dbContext.Events.SingleAsync(x => x.Id == eventId)).Status);
    }

    [Fact]
    public async Task Organization_scope_is_enforced_for_create_update_and_list()
    {
        var org = await CreateOrganizationAsync();
        var other = await CreateOrganizationAsync();
        var eventId = await CreateDraftAsync(org);
        var (outsiderToken, _) = await CreateUserAsync("outsider", SystemRoles.Organizer);

        // Người ngoài: 404 (không lộ tổ chức/sự kiện), Staff: 403.
        foreach (var token in new[] { outsiderToken, other.OwnerToken })
        {
            await AssertMessageAsync(
                await SendAsync(HttpMethod.Post, $"/api/organizations/{org.Id}/events", token, EventBody("Mạo danh")),
                HttpStatusCode.NotFound);
            await AssertMessageAsync(
                await SendAsync(HttpMethod.Get, $"/api/organizations/{org.Id}/events", token),
                HttpStatusCode.NotFound);
            await AssertMessageAsync(
                await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", token, EventBody("Mạo danh")),
                HttpStatusCode.NotFound);
            await AssertMessageAsync(
                await SendAsync(HttpMethod.Post, $"/api/events/{eventId}/submit", token),
                HttpStatusCode.NotFound);
        }

        // BR13: Staff chưa là Ban tổ chức nên bị chặn ngay ở policy.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await SendAsync(HttpMethod.Post, $"/api/organizations/{org.Id}/events", org.StaffToken, EventBody("Mạo danh"))).StatusCode);
        // BR13: Staff chưa là Ban tổ chức nên bị chặn ngay ở policy.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await SendAsync(HttpMethod.Get, $"/api/organizations/{org.Id}/events", org.StaffToken)).StatusCode);
        // BR13: Staff chưa là Ban tổ chức nên bị chặn ngay ở policy.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.StaffToken, EventBody("Mạo danh"))).StatusCode);

        // Không đăng nhập: 401 body rỗng.
        var anonymous = await _client.GetAsync($"/api/organizations/{org.Id}/events");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(0, (await anonymous.Content.ReadAsByteArrayAsync()).Length);

        // Danh sách của tổ chức: mảng thuần, chỉ sự kiện của tổ chức, lọc theo trạng thái.
        await SeedEventAsync(org.Id, org.OwnerId, "Đang bán", EventStatus.Published);
        await SeedEventAsync(other.Id, other.OwnerId, "Tổ chức khác", EventStatus.Published);

        var all = await ReadJsonAsync(await SendAsync(HttpMethod.Get, $"/api/organizations/{org.Id}/events", org.ManagerToken));
        Assert.Equal(JsonValueKind.Array, all.ValueKind);
        Assert.Equal(2, all.GetArrayLength());
        Assert.All(all.EnumerateArray(), x => Assert.Equal(org.Id, x.GetProperty("organizationId").GetGuid()));

        var drafts = await ReadJsonAsync(await SendAsync(HttpMethod.Get, $"/api/organizations/{org.Id}/events?status=draft", org.OwnerToken));
        Assert.Equal(eventId, Assert.Single(drafts.EnumerateArray()).GetProperty("id").GetGuid());

        await AssertMessageAsync(
            await SendAsync(HttpMethod.Get, $"/api/organizations/{org.Id}/events?status=Archived", org.OwnerToken),
            HttpStatusCode.BadRequest,
            withErrors: true);
    }

    [Fact]
    public async Task Create_and_update_validation_use_existing_error_shapes()
    {
        var org = await CreateOrganizationAsync();

        // DataAnnotations → ValidationProblemDetails (khóa PascalCase như API hiện có).
        var missingTitle = await SendAsync(HttpMethod.Post, $"/api/organizations/{org.Id}/events",
            org.OwnerToken, EventBody(""));
        await AssertValidationProblemAsync(missingTitle, "Title");

        // Quy tắc nghiệp vụ → { message, errors }.
        var past = await SendAsync(HttpMethod.Post, $"/api/organizations/{org.Id}/events",
            org.OwnerToken, EventBody("Quá khứ", startsAt: DateTimeOffset.UtcNow.AddDays(-1)));
        var errors = await AssertMessageAsync(past, HttpStatusCode.BadRequest, withErrors: true);
        Assert.Contains("Thời gian bắt đầu phải ở tương lai.", errors);

        // Thể loại không tồn tại → { message } không có errors.
        await AssertMessageAsync(
            await SendAsync(HttpMethod.Post, $"/api/organizations/{org.Id}/events", org.OwnerToken,
                EventBody("Thể loại lạ", categoryId: Guid.NewGuid())),
            HttpStatusCode.BadRequest);

        // Sửa thời gian làm loại vé hiện có (giữ nguyên) không còn hợp lệ.
        var eventId = await CreateDraftAsync(org);
        var shortened = EventBody("Rút ngắn", withTickets: false, endsAfterStartHours: 1,
            startsAt: DateTimeOffset.UtcNow.AddDays(1));
        await AssertMessageAsync(
            await SendAsync(HttpMethod.Put, $"/api/events/{eventId}", org.OwnerToken, shortened),
            HttpStatusCode.BadRequest,
            withErrors: true);
    }

    [Fact]
    public async Task Public_search_filters_and_paginates_published_events_only()
    {
        var org = await CreateOrganizationAsync();
        var categories = await ReadJsonAsync(await _client.GetAsync("/api/event-categories"));
        var otherCategoryId = categories.EnumerateArray()
            .Select(x => x.GetProperty("id").GetGuid())
            .First(x => x != MusicCategoryId);

        await SeedEventAsync(org.Id, org.OwnerId, "Đêm nhạc Hà Nội", EventStatus.Published, startsInDays: 5, price: 200_000m);
        await SeedEventAsync(org.Id, org.OwnerId, "Hòa nhạc Sài Gòn", EventStatus.Published, startsInDays: 10, city: "Hồ Chí Minh", price: 800_000m);
        await SeedEventAsync(org.Id, org.OwnerId, "Hội thảo công nghệ", EventStatus.Published, startsInDays: 20, categoryId: otherCategoryId, price: 0m);
        // Không xuất hiện: chưa công khai, đã hủy, đã kết thúc.
        await SeedEventAsync(org.Id, org.OwnerId, "Nhạc nháp", EventStatus.Approved);
        await SeedEventAsync(org.Id, org.OwnerId, "Nhạc đã hủy", EventStatus.Cancelled);
        await SeedEventAsync(org.Id, org.OwnerId, "Nhạc đã diễn", EventStatus.Published, startsInDays: -3);

        var all = await _client.GetAsync("/api/events");
        Assert.Equal(HttpStatusCode.OK, all.StatusCode);
        Assert.Equal("3", all.Headers.GetValues("X-Total-Count").Single());
        var allBody = await ReadJsonAsync(all);
        Assert.Equal(JsonValueKind.Array, allBody.ValueKind);
        Assert.Equal(
            ["Đêm nhạc Hà Nội", "Hòa nhạc Sài Gòn", "Hội thảo công nghệ"],
            Titles(allBody));
        var first = allBody[0];
        Assert.Equal(PublicEventKeys.Order(), KeysOf(first));
        Assert.Equal("Published", first.GetProperty("status").GetString());

        Assert.Equal(["Đêm nhạc Hà Nội", "Hòa nhạc Sài Gòn"], await SearchTitlesAsync("q=NH%E1%BA%A0C"));
        Assert.Equal(["Hội thảo công nghệ"], await SearchTitlesAsync($"categoryId={otherCategoryId}"));
        Assert.Equal(["Hòa nhạc Sài Gòn"], await SearchTitlesAsync("city=h%E1%BB%93%20ch%C3%AD%20minh"));
        Assert.Equal(["Hòa nhạc Sài Gòn", "Hội thảo công nghệ"],
            await SearchTitlesAsync($"from={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(7).ToString("O"))}"));
        Assert.Equal(["Đêm nhạc Hà Nội"],
            await SearchTitlesAsync($"to={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(7).ToString("O"))}"));
        Assert.Equal(["Đêm nhạc Hà Nội", "Hòa nhạc Sài Gòn"], await SearchTitlesAsync("minPrice=100000"));
        Assert.Equal(["Đêm nhạc Hà Nội", "Hội thảo công nghệ"], await SearchTitlesAsync("maxPrice=500000"));
        Assert.Equal(["Hòa nhạc Sài Gòn"], await SearchTitlesAsync("minPrice=300000&maxPrice=900000"));

        var page2 = await _client.GetAsync("/api/events?page=2&pageSize=2");
        Assert.Equal("3", page2.Headers.GetValues("X-Total-Count").Single());
        Assert.Equal(["Hội thảo công nghệ"], Titles(await ReadJsonAsync(page2)));

        // Tham số sai → ValidationProblemDetails.
        await AssertValidationProblemAsync(await _client.GetAsync("/api/events?pageSize=0"), "PageSize");
        await AssertValidationProblemAsync(await _client.GetAsync("/api/events?minPrice=10&maxPrice=5"), "MaxPrice");
    }

    [Fact]
    public async Task Swagger_describes_new_event_routes_with_existing_shapes()
    {
        await using var devFactory = _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Reservation:SweepInterval"] = "00:00:00",
                    ["Bootstrap:PlatformAdminEmail"] = ""
                }));
        });
        using var client = devFactory.CreateClient();
        var paths = (await ReadJsonAsync(await client.GetAsync("/swagger/v1/swagger.json"))).GetProperty("paths");

        var search = paths.GetProperty("/api/events").GetProperty("get").GetProperty("responses");
        var searchItems = search.GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.Equal("array", searchItems.GetProperty("type").GetString());
        Assert.EndsWith("/EventResponse", searchItems.GetProperty("items").GetProperty("$ref").GetString());
        Assert.EndsWith("/ValidationProblemDetails", SchemaRef(search, "400", "application/problem+json"));

        Assert.EndsWith("/EventResponse", SchemaRef(
            paths.GetProperty("/api/events/{slug}").GetProperty("get").GetProperty("responses"), "200", "application/json"));
        Assert.EndsWith("/MessageResponse", SchemaRef(
            paths.GetProperty("/api/events/{slug}").GetProperty("get").GetProperty("responses"), "404", "application/json"));

        var createDraft = paths.GetProperty("/api/organizations/{organizationId}/events").GetProperty("post").GetProperty("responses");
        Assert.EndsWith("/ManagedEventResponse", SchemaRef(createDraft, "201", "application/json"));
        Assert.EndsWith("/MessageResponse", SchemaRef(createDraft, "400", "application/json"));
        Assert.EndsWith("/ValidationProblemDetails", SchemaRef(createDraft, "400", "application/problem+json"));
        Assert.False(createDraft.GetProperty("401").TryGetProperty("content", out _));

        foreach (var path in new[]
        {
            "/api/events/{eventId}/submit",
            "/api/events/{eventId}/publish",
            "/api/events/{eventId}/cancel",
            "/api/admin/events/{eventId}/approve",
            "/api/admin/events/{eventId}/reject"
        })
        {
            var responses = paths.GetProperty(path).GetProperty("post").GetProperty("responses");
            Assert.EndsWith("/ManagedEventResponse", SchemaRef(responses, "200", "application/json"));
            Assert.EndsWith("/MessageResponse", SchemaRef(responses, "409", "application/json"));
        }

        var list = paths.GetProperty("/api/organizations/{organizationId}/events").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");
        Assert.EndsWith("/ManagedEventResponse", list.GetProperty("items").GetProperty("$ref").GetString());
        Assert.True(paths.TryGetProperty("/api/admin/events", out _));
    }

    // ───────────────────────── Helpers ─────────────────────────

    private static readonly string[] PublicEventKeys =
    [
        "id", "title", "slug", "description", "categoryId", "categoryName", "organizationId",
        "organizationName", "venueName", "address", "city", "coverImageFileId", "coverImageUrl",
        "startsAt", "endsAt", "status", "createdAt", "publishedAt", "detailImages", "ticketTypes"
    ];

    private sealed record TestOrganization(
        Guid Id,
        Guid OwnerId,
        string OwnerToken,
        string ManagerToken,
        string StaffToken);

    private async Task<TestOrganization> CreateOrganizationAsync()
    {
        var (ownerToken, ownerEmail) = await CreateUserAsync("owner", SystemRoles.Organizer);
        var organizationId = (await ReadJsonAsync(await SendAsync(HttpMethod.Post, "/api/organizations", ownerToken, new
        {
            name = $"Công ty {Guid.NewGuid():N}"[..20],
            contactEmail = "company@example.com",
            contactPhone = "0900000000",
            address = "HCM"
        }))).GetProperty("id").GetGuid();

        // BR13: Manager quản lý sự kiện nên phải có vai Ban tổ chức. Staff (soát vé) vẫn là Khách hàng.
        var (managerToken, managerEmail) = await CreateUserAsync("manager", SystemRoles.Organizer);
        var (staffToken, staffEmail) = await CreateUserAsync("staff");
        foreach (var (email, role) in new[] { (managerEmail, 2), (staffEmail, 3) })
        {
            Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post,
                $"/api/organizations/{organizationId}/members", ownerToken, new { email, role })).StatusCode);
        }

        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var ownerId = await dbContext.Users.Where(x => x.Email == ownerEmail).Select(x => x.Id).SingleAsync();

        return new(organizationId, ownerId, ownerToken, managerToken, staffToken);
    }

    /// <summary>Body PUT giống hệt sự kiện hiện tại (không gửi loại vé).</summary>
    private async Task<Dictionary<string, object?>> CurrentBodyAsync(Guid eventId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var evt = await db.Events.AsNoTracking().SingleAsync(x => x.Id == eventId);
        return new Dictionary<string, object?>
        {
            ["title"] = evt.Title,
            ["description"] = evt.Description,
            ["categoryId"] = evt.CategoryId,
            ["venueName"] = evt.VenueName,
            ["address"] = evt.Address,
            ["city"] = evt.City,
            ["startsAt"] = evt.StartsAt,
            ["endsAt"] = evt.EndsAt,
            ["coverImageFileId"] = evt.CoverImageFileId,
            ["ticketTypes"] = null
        };
    }

    private async Task<Guid> GetStaffMemberIdAsync(Guid organizationId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        return await db.OrganizationMembers
            .Where(x => x.OrganizationId == organizationId && x.Role == OrganizationMemberRole.Staff)
            .Select(x => x.Id)
            .SingleAsync();
    }

    /// <summary>Seed một vé đã thanh toán (tắt khóa ngoại để khỏi tạo Reservation).</summary>
    private async Task SeedPaidTicketAsync(Guid eventId, Guid ticketTypeId, Guid buyerId, string qrToken)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
        var order = new Order
        {
            OrderCode = $"ORD-{Guid.NewGuid():N}"[..20],
            UserId = buyerId,
            EventId = eventId,
            ReservationId = Guid.NewGuid(),
            CustomerName = "Customer",
            CustomerEmail = "customer@example.com",
            CustomerPhone = "0900000000",
            TotalAmount = 200_000m,
            Status = OrderStatus.Paid,
            CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5),
            PaidAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            RowVersion = [1]
        };
        var item = new OrderItem
        {
            OrderId = order.Id,
            TicketTypeId = ticketTypeId,
            TicketTypeName = "Thường",
            UnitPrice = 200_000m,
            Quantity = 1
        };
        order.Items.Add(item);
        db.Orders.Add(order);
        db.Tickets.Add(new Ticket
        {
            OrderItemId = item.Id,
            TicketCode = $"TKT-{Guid.NewGuid():N}"[..20],
            QrTokenHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(qrToken))),
            Status = TicketStatus.Valid,
            IssuedAt = DateTimeOffset.UtcNow,
            RowVersion = [1]
        });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON;");
    }

    /// <summary>Seed giữ chỗ đã đóng + đơn + giao dịch với trạng thái cho trước (khóa ngoại thật).</summary>
    private async Task<Guid> SeedClosedOrderAsync(
        Guid eventId, Guid ticketTypeId, Guid buyerId, OrderStatus orderStatus, PaymentStatus paymentStatus)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var now = DateTimeOffset.UtcNow;
        var reservation = new Reservation
        {
            UserId = buyerId,
            EventId = eventId,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            RequestHash = "seed",
            Status = ReservationStatus.Converted,
            CreatedAt = now.AddHours(-2),
            ExpiresAt = now.AddHours(-2).AddMinutes(10),
            ClosedAt = now.AddHours(-2).AddMinutes(1),
            RowVersion = [1]
        };
        db.Reservations.Add(reservation);
        db.ReservationItems.Add(new ReservationItem
        {
            ReservationId = reservation.Id,
            TicketTypeId = ticketTypeId,
            Quantity = 1,
            UnitPriceSnapshot = 200_000m
        });
        var order = new Order
        {
            OrderCode = $"ORD-{Guid.NewGuid():N}"[..20],
            UserId = buyerId,
            EventId = eventId,
            ReservationId = reservation.Id,
            CustomerName = "Customer",
            CustomerEmail = "customer@example.com",
            CustomerPhone = "0900000000",
            TotalAmount = 200_000m,
            Status = orderStatus,
            CreatedAt = now.AddHours(-2),
            ExpiresAt = now.AddHours(-2).AddMinutes(10),
            PaidAt = orderStatus is OrderStatus.Paid or OrderStatus.Refunded ? now.AddHours(-2) : null,
            RowVersion = [1]
        };
        order.Items.Add(new OrderItem
        {
            OrderId = order.Id,
            TicketTypeId = ticketTypeId,
            TicketTypeName = "Thường",
            UnitPrice = 200_000m,
            Quantity = 1
        });
        db.Orders.Add(order);
        db.Payments.Add(new Payment
        {
            OrderId = order.Id,
            Provider = "PAYMENTGATE",
            PaymentReference = $"EGO-{Guid.NewGuid():N}"[..20],
            Amount = 200_000m,
            Status = paymentStatus,
            CreatedAt = now.AddHours(-2),
            RowVersion = [1]
        });
        await db.SaveChangesAsync();
        return order.Id;
    }

    private async Task<(string Slug, Guid TicketTypeId)> GetSlugAndTicketTypeAsync(Guid eventId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var slug = await db.Events.Where(x => x.Id == eventId).Select(x => x.Slug).SingleAsync();
        var ticketTypeId = await db.TicketTypes.Where(x => x.EventId == eventId).Select(x => x.Id).FirstAsync();
        return (slug, ticketTypeId);
    }

    private async Task<HttpResponseMessage> ReserveAsync(string token, Guid eventId, Guid ticketTypeId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/reservations")
        {
            Content = JsonContent.Create(new
            {
                eventId,
                items = new[] { new { ticketTypeId, quantity = 1 } }
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await _client.SendAsync(request);
    }

    private async Task<Guid> CreateDraftAsync(TestOrganization org)
    {
        var response = await SendAsync(HttpMethod.Post, $"/api/organizations/{org.Id}/events", org.OwnerToken, EventBody("Nháp"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("id").GetGuid();
    }

    private async Task<Guid> SeedEventAsync(
        Guid organizationId,
        Guid createdByUserId,
        string title,
        EventStatus status,
        int startsInDays = 10,
        string city = "Hà Nội",
        Guid? categoryId = null,
        decimal price = 200_000m,
        int soldQuantity = 0)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var startsAt = DateTimeOffset.UtcNow.AddDays(startsInDays);
        var evt = new Event
        {
            OrganizationId = organizationId,
            CategoryId = categoryId ?? MusicCategoryId,
            CreatedByUserId = createdByUserId,
            Title = title,
            Slug = $"seed-{Guid.NewGuid():N}",
            Description = "Mô tả",
            VenueName = "Nhà hát",
            Address = "1 Tràng Tiền",
            City = city,
            StartsAt = startsAt,
            EndsAt = startsAt.AddHours(3),
            Status = status,
            PublishedAt = status == EventStatus.Published ? DateTimeOffset.UtcNow : null,
            RowVersion = [1]
        };
        dbContext.Events.Add(evt);
        dbContext.TicketTypes.Add(new TicketType
        {
            EventId = evt.Id,
            Name = "Thường",
            Price = price,
            TotalQuantity = 100,
            SoldQuantity = soldQuantity,
            MaxQuantityPerOrder = 5,
            SaleStartsAt = DateTimeOffset.UtcNow.AddDays(-30),
            SaleEndsAt = startsAt,
            RowVersion = [1]
        });
        await dbContext.SaveChangesAsync();
        return evt.Id;
    }

    /// <summary>withTickets = false gửi "ticketTypes": null (giữ nguyên / chưa có loại vé).</summary>
    private static object EventBody(
        string title,
        bool withTickets = true,
        Guid? categoryId = null,
        DateTimeOffset? startsAt = null,
        string address = "1 Tràng Tiền",
        int endsAfterStartHours = 4)
    {
        var start = startsAt ?? DateTimeOffset.UtcNow.AddDays(10);
        var end = start.AddHours(endsAfterStartHours);
        var saleStart = DateTimeOffset.UtcNow.AddHours(-1);
        // Ngừng bán đúng lúc sự kiện kết thúc mặc định (10 ngày + 4 giờ).
        var saleEnd = DateTimeOffset.UtcNow.AddDays(10).AddHours(3);

        return new
        {
            title,
            description = "<p>Mô tả sự kiện</p>",
            categoryId = categoryId ?? MusicCategoryId,
            venueName = "Nhà hát Lớn",
            address,
            city = "Hà Nội",
            startsAt = start,
            endsAt = end,
            ticketTypes = withTickets
                ? new object[]
                {
                    new { name = "Thường", price = 200_000m, totalQuantity = 100, maxQuantityPerOrder = 5, saleStartsAt = saleStart, saleEndsAt = saleEnd },
                    new { name = "VIP", price = 500_000m, totalQuantity = 20, maxQuantityPerOrder = 2, saleStartsAt = saleStart, saleEndsAt = saleEnd }
                }
                : null
        };
    }

    private async Task<List<string>> SearchTitlesAsync(string query)
    {
        var response = await _client.GetAsync($"/api/events?{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Titles(await ReadJsonAsync(response));
    }

    private static List<string> Titles(JsonElement array) =>
        array.EnumerateArray().Select(x => x.GetProperty("title").GetString()!).ToList();

    /// <summary>Body lỗi nghiệp vụ { message } hoặc { message, errors }; trả về errors.</summary>
    private static async Task<List<string>> AssertMessageAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        bool withErrors = false)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var body = await ReadJsonAsync(response);
        Assert.Equal(
            (withErrors ? new[] { "errors", "message" } : ["message"]).Order(),
            KeysOf(body));
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));
        return withErrors
            ? body.GetProperty("errors").EnumerateArray().Select(x => x.GetString()!).ToList()
            : [];
    }

    private static async Task AssertValidationProblemAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await ReadJsonAsync(response);
        Assert.Equal(ProblemKeys.Order(), KeysOf(body));
        Assert.True(body.GetProperty("errors").TryGetProperty(field, out _), $"Thiếu lỗi cho {field}");
    }

    private static string? SchemaRef(JsonElement responses, string status, string mediaType) =>
        responses.GetProperty(status).GetProperty("content").GetProperty(mediaType)
            .GetProperty("schema").GetProperty("$ref").GetString();

    private static List<string> KeysOf(JsonElement element) =>
        element.EnumerateObject().Select(x => x.Name).Order().ToList();

    private async Task<(string Token, string Email)> CreateUserAsync(
        string prefix,
        string role = SystemRoles.Customer)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";
        await _baseFactory.CreateUserAsync(email, ValidPassword, role: role);
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = ValidPassword });
        login.EnsureSuccessStatusCode();
        return ((await ReadJsonAsync(login)).GetProperty("accessToken").GetString()!, email);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string token,
        object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        return await _client.SendAsync(request);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}
