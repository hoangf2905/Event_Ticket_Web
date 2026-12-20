using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Application.Events;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// FR70 / UC27-3A: thao tác quản trị được ghi lại kèm người làm, thời điểm
/// và giá trị trước/sau, trong cùng transaction với thao tác.
/// </summary>
public sealed class AdminAuditLogApiTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private static readonly Guid MusicCategoryId =
        Guid.Parse("0d6f2a1e-6c1b-4b1e-9a51-1f0a8d6e3b01");

    private readonly AuthApiFactory _baseFactory = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = _baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEventApprovalNotifier>();
                services.AddSingleton<IEventApprovalNotifier>(
                    new CapturingEventApprovalNotifier());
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
    public async Task Approving_event_writes_audit_with_before_after()
    {
        var (creatorToken, _, _) = await CreateUserAsync("audit-creator");
        var (adminToken, adminId, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);
        var eventId = await CreatePendingEventAsync(creatorToken);

        var approve = await SendAsync(
            HttpMethod.Post, $"/api/admin/events/{eventId}/approve", adminToken, new { });
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var log = Assert.Single(await db.AdminAuditLogs.ToListAsync());
        Assert.Equal("event.approve", log.Action);
        Assert.Equal("Event", log.TargetType);
        Assert.Equal(eventId.ToString(), log.TargetId);
        Assert.Equal(adminId, log.ActorUserId);
        Assert.Contains("\"status\":\"PendingApproval\"", log.BeforeJson);
        Assert.Contains("\"status\":\"Approved\"", log.AfterJson);
    }

    [Fact]
    public async Task Assign_role_audit_records_old_and_new_roles()
    {
        var (_, customerId, _) = await CreateUserAsync("audit-target");
        var (adminToken, adminId, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);

        var assign = await SendAsync(
            HttpMethod.Put,
            $"/api/platform-admin/users/{customerId}/system-role",
            adminToken,
            new { role = SystemRoles.Organizer });
        Assert.Equal(HttpStatusCode.OK, assign.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var log = Assert.Single(await db.AdminAuditLogs.ToListAsync());
        Assert.Equal("user.assign-role", log.Action);
        Assert.Equal("User", log.TargetType);
        Assert.Equal(customerId.ToString(), log.TargetId);
        Assert.Equal(adminId, log.ActorUserId);
        Assert.Contains("\"Customer\"", log.BeforeJson);
        Assert.DoesNotContain("\"Organizer\"", log.BeforeJson);
        Assert.Contains("\"Organizer\"", log.AfterJson);
    }

    [Fact]
    public async Task Update_status_audit_records_is_active_change()
    {
        var (_, customerId, _) = await CreateUserAsync("audit-lock");
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);

        var lockResponse = await SendAsync(
            HttpMethod.Put,
            $"/api/platform-admin/users/{customerId}/status",
            adminToken,
            new { isActive = false });
        Assert.Equal(HttpStatusCode.OK, lockResponse.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var log = Assert.Single(await db.AdminAuditLogs.ToListAsync());
        Assert.Equal("user.update-status", log.Action);
        Assert.Contains("\"isActive\":true", log.BeforeJson);
        Assert.Contains("\"isActive\":false", log.AfterJson);
    }

    [Fact]
    public async Task Failed_admin_action_writes_nothing()
    {
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);

        var approve = await SendAsync(
            HttpMethod.Post, $"/api/admin/events/{Guid.NewGuid()}/approve", adminToken, new { });
        Assert.Equal(HttpStatusCode.NotFound, approve.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(0, await db.AdminAuditLogs.CountAsync());
    }

    [Fact]
    public async Task Category_create_audit_has_new_id()
    {
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);

        var create = await SendAsync(
            HttpMethod.Post,
            "/api/event-categories",
            adminToken,
            new { name = "Ẩm thực", description = "Lễ hội ẩm thực" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var categoryId = (await ReadJsonAsync(create)).GetProperty("id").GetGuid();

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var log = Assert.Single(await db.AdminAuditLogs.ToListAsync());
        Assert.Equal("category.create", log.Action);
        Assert.Equal("EventCategory", log.TargetType);
        Assert.Equal(categoryId.ToString(), log.TargetId);
        Assert.Null(log.BeforeJson);
        Assert.Contains("\"name\":\"Ẩm thực\"", log.AfterJson);
    }

    [Fact]
    public async Task Category_update_audit_records_description_change()
    {
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);
        var create = await SendAsync(
            HttpMethod.Post,
            "/api/event-categories",
            adminToken,
            new { name = "Ẩm thực", description = "Mô tả cũ" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await ReadJsonAsync(create);
        var categoryId = created.GetProperty("id").GetGuid();
        var slug = created.GetProperty("slug").GetString();

        var update = await SendAsync(
            HttpMethod.Put,
            $"/api/event-categories/{categoryId}",
            adminToken,
            new { name = "Ẩm thực", slug, description = "Mô tả mới" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var log = Assert.Single(await db.AdminAuditLogs
            .Where(x => x.Action == "category.update")
            .ToListAsync());
        Assert.Contains("\"description\":\"Mô tả cũ\"", log.BeforeJson);
        Assert.Contains("\"description\":\"Mô tả mới\"", log.AfterJson);
    }

    [Fact]
    public async Task Customer_gets_403_on_audit_logs()
    {
        var (customerToken, _, _) = await CreateUserAsync("audit-customer");

        var response = await SendAsync(HttpMethod.Get, "/api/admin/audit-logs", customerToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Lists_newest_first_and_filters_by_action_and_target()
    {
        var (creatorToken, _, _) = await CreateUserAsync("audit-creator");
        var (adminToken, adminId, adminEmail) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);
        var approvedId = await CreatePendingEventAsync(creatorToken);
        var rejectedId = await CreatePendingEventAsync(creatorToken);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(
            HttpMethod.Post, $"/api/admin/events/{approvedId}/approve", adminToken, new { })).StatusCode);
        await Task.Delay(20);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(
            HttpMethod.Post, $"/api/admin/events/{rejectedId}/reject", adminToken, new { note = "Thiếu ảnh." })).StatusCode);

        var all = await SendAsync(HttpMethod.Get, "/api/admin/audit-logs", adminToken);
        Assert.Equal(HttpStatusCode.OK, all.StatusCode);
        Assert.Equal("2", all.Headers.GetValues("X-Total-Count").Single());
        var allItems = await ReadJsonAsync(all);
        Assert.Equal(2, allItems.GetArrayLength());
        Assert.Equal("event.reject", allItems[0].GetProperty("action").GetString());
        Assert.Equal("Thiếu ảnh.", allItems[0].GetProperty("reason").GetString());

        var approvals = await ReadJsonAsync(await SendAsync(
            HttpMethod.Get, "/api/admin/audit-logs?action=event.approve", adminToken));
        var approval = Assert.Single(approvals.EnumerateArray());
        Assert.Equal(adminEmail, approval.GetProperty("actorEmail").GetString());
        Assert.Equal(adminId, approval.GetProperty("actorUserId").GetGuid());
        Assert.Equal(approvedId.ToString(), approval.GetProperty("targetId").GetString());

        var byTarget = await ReadJsonAsync(await SendAsync(
            HttpMethod.Get, $"/api/admin/audit-logs?targetType=Event&targetId={rejectedId}", adminToken));
        Assert.Equal("event.reject", Assert.Single(byTarget.EnumerateArray()).GetProperty("action").GetString());
    }

    [Fact]
    public async Task Paging_and_invalid_page_size()
    {
        var (creatorToken, _, _) = await CreateUserAsync("audit-creator");
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);
        for (var i = 0; i < 3; i++)
        {
            var eventId = await CreatePendingEventAsync(creatorToken);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(
                HttpMethod.Post, $"/api/admin/events/{eventId}/approve", adminToken, new { })).StatusCode);
        }

        var page2 = await SendAsync(HttpMethod.Get, "/api/admin/audit-logs?page=2&pageSize=2", adminToken);
        Assert.Equal(HttpStatusCode.OK, page2.StatusCode);
        Assert.Equal("3", page2.Headers.GetValues("X-Total-Count").Single());
        Assert.Equal(1, (await ReadJsonAsync(page2)).GetArrayLength());

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(
            HttpMethod.Get, "/api/admin/audit-logs?pageSize=101", adminToken)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(
            HttpMethod.Get, "/api/admin/audit-logs?page=0", adminToken)).StatusCode);
    }

    [Fact]
    public async Task Audit_log_correlation_id_matches_response_header()
    {
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);

        var create = await SendAsync(
            HttpMethod.Post, "/api/event-categories", adminToken, new { name = "Thể thao điện tử" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var correlationId = Assert.Single(create.Headers.GetValues("X-Correlation-Id"));

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(correlationId, Assert.Single(await db.AdminAuditLogs.ToListAsync()).CorrelationId);
    }

    // ───────────────────────── Helpers ─────────────────────────

    private async Task<Guid> CreatePendingEventAsync(string token)
    {
        var start = DateTimeOffset.UtcNow.AddDays(10);
        var response = await SendAsync(HttpMethod.Post, "/api/events", token, new
        {
            organizerName = "Ban nhạc Test",
            organizerInfo = "Ban tổ chức thử nghiệm",
            title = "Đêm nhạc nhật ký",
            description = "<p>Mô tả sự kiện</p>",
            categoryId = MusicCategoryId,
            venueName = "Nhà hát Lớn",
            address = "1 Tràng Tiền",
            city = "Hà Nội",
            startsAt = start,
            endsAt = start.AddHours(4),
            ticketTypes = new object[]
            {
                new
                {
                    name = "Thường",
                    price = 200_000m,
                    totalQuantity = 100,
                    maxQuantityPerOrder = 5,
                    saleStartsAt = DateTimeOffset.UtcNow.AddHours(-1),
                    saleEndsAt = start
                }
            }
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("id").GetGuid();
    }

    private async Task<(string Token, Guid UserId, string Email)> CreateUserAsync(
        string prefix,
        string role = SystemRoles.Customer)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";
        var user = await _baseFactory.CreateUserAsync(email, ValidPassword, role: role);
        var login = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = ValidPassword });
        login.EnsureSuccessStatusCode();
        return ((await ReadJsonAsync(login)).GetProperty("accessToken").GetString()!, user.Id, email);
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
            request.Content = new StringContent(
                JsonSerializer.Serialize(body),
                Encoding.UTF8,
                "application/json");
        }

        return await _client.SendAsync(request);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
}
