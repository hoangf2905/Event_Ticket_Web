using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EventGO.Application.Auditing;
using EventGO.Application.Authentication;
using EventGO.Application.Events;
using EventGO.Domain.Entities;
using EventGO.Infrastructure.Auditing;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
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
        var (creatorToken, _, _) = await CreateUserAsync("audit-creator", SystemRoles.Organizer);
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
        Assert.Contains("\"status\":\"Published\"", log.AfterJson);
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
        var (creatorToken, _, _) = await CreateUserAsync("audit-creator", SystemRoles.Organizer);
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
    public async Task System_action_without_actor_lists_as_he_thong()
    {
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);
        var targetId = Guid.NewGuid().ToString();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            db.AdminAuditLogs.Add(new AdminAuditLog
            {
                ActorUserId = null,
                Action = AdminAuditActions.UserAssignRole,
                TargetType = AdminAuditTargets.User,
                TargetId = targetId,
                BeforeJson = "{\"roles\":[\"Customer\"]}",
                AfterJson = "{\"roles\":[\"Organizer\"]}",
                Reason = "Nâng vai tự động"
            });
            await db.SaveChangesAsync();
        }

        var response = await SendAsync(HttpMethod.Get, "/api/admin/audit-logs?targetId=" + targetId, adminToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var log = Assert.Single((await ReadJsonAsync(response)).EnumerateArray());
        Assert.Equal(JsonValueKind.Null, log.GetProperty("actorUserId").ValueKind);
        Assert.Equal("Hệ thống", log.GetProperty("actorName").GetString());
        Assert.Equal(string.Empty, log.GetProperty("actorEmail").GetString());
        Assert.Equal("1", response.Headers.GetValues("X-Total-Count").Single());
    }

    [Fact]
    public async Task Paging_and_invalid_page_size()
    {
        var (creatorToken, _, _) = await CreateUserAsync("audit-creator", SystemRoles.Organizer);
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

    [Fact]
    public async Task Rejecting_again_records_previous_review_note_in_before()
    {
        var (creatorToken, _, _) = await CreateUserAsync("audit-creator", SystemRoles.Organizer);
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);
        var eventId = await CreatePendingEventAsync(creatorToken);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(
            HttpMethod.Post, $"/api/admin/events/{eventId}/reject", adminToken, new { note = "Thiếu ảnh." })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(
            HttpMethod.Post, $"/api/events/{eventId}/submit", creatorToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(
            HttpMethod.Post, $"/api/admin/events/{eventId}/reject", adminToken, new { note = "Sai giờ." })).StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var logs = (await db.AdminAuditLogs.ToListAsync()).OrderBy(x => x.CreatedAt).ToList();
        Assert.Equal(2, logs.Count);
        Assert.Contains("\"lastReviewNote\":null", logs[0].BeforeJson);
        Assert.Contains("\"lastReviewNote\":\"Thiếu ảnh.\"", logs[0].AfterJson);
        Assert.Contains("\"lastReviewNote\":\"Thiếu ảnh.\"", logs[1].BeforeJson);
        Assert.Contains("\"lastReviewNote\":\"Sai giờ.\"", logs[1].AfterJson);
    }

    // Lỗi lưu xảy ra SAU khi đã gọi Add: cả thao tác lẫn nhật ký đều không được lưu.
    [Fact]
    public async Task Save_failure_after_audit_add_persists_neither_action_nor_audit()
    {
        var (creatorToken, _, _) = await CreateUserAsync("audit-creator", SystemRoles.Organizer);
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);
        var eventId = await CreatePendingEventAsync(creatorToken);

        await using var failingFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.AddScoped<AdminAuditLogger>();
                services.RemoveAll<IAdminAuditLogger>();
                services.AddScoped<IAdminAuditLogger>(sp => new SaveBreakingAuditLogger(
                    sp.GetRequiredService<AdminAuditLogger>(),
                    sp.GetRequiredService<EventGoDbContext>()));
            }));
        using var failingClient = failingFactory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/admin/events/{eventId}/approve")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await failingClient.SendAsync(request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(0, await db.AdminAuditLogs.CountAsync());
        Assert.Equal(
            EventGO.Domain.Enums.EventStatus.PendingApproval,
            (await db.Events.SingleAsync(x => x.Id == eventId)).Status);
    }

    [Fact]
    public async Task Category_update_status_audit_records_is_active_change()
    {
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);
        var create = await SendAsync(
            HttpMethod.Post, "/api/event-categories", adminToken, new { name = "Hội chợ" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var categoryId = (await ReadJsonAsync(create)).GetProperty("id").GetGuid();

        var disable = await SendAsync(
            HttpMethod.Patch, $"/api/event-categories/{categoryId}/status", adminToken, new { isActive = false });
        Assert.Equal(HttpStatusCode.OK, disable.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var log = Assert.Single(await db.AdminAuditLogs
            .Where(x => x.Action == "category.update-status")
            .ToListAsync());
        Assert.Equal(categoryId.ToString(), log.TargetId);
        Assert.Contains("\"isActive\":true", log.BeforeJson);
        Assert.Contains("\"isActive\":false", log.AfterJson);
    }

    // Admin khác vừa đổi trạng thái sau khi người dùng đã được nạp: dữ liệu
    // "trước" đã cũ nên thao tác phải bị từ chối, không ghi nhật ký sai.
    [Fact]
    public async Task Status_update_on_stale_user_is_rejected_without_audit()
    {
        var (_, targetId, _) = await CreateUserAsync("audit-stale");
        var (adminToken, adminId, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);

        await using var staleScope = _factory.Services.CreateAsyncScope();
        var staleUsers = staleScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await staleUsers.FindByIdAsync(targetId.ToString()))!.IsActive);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(
            HttpMethod.Put, $"/api/platform-admin/users/{targetId}/status", adminToken, new { isActive = false })).StatusCode);

        var staleService = staleScope.ServiceProvider.GetRequiredService<IAccountAdministrationService>();
        var result = await staleService.UpdateAccountStatusAsync(adminId, targetId, false);

        Assert.Equal(AccountAdministrationError.Conflict, result.Error);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var log = Assert.Single(await db.AdminAuditLogs.ToListAsync());
        Assert.Contains("\"isActive\":true", log.BeforeJson);
    }

    [Fact]
    public async Task Anonymous_gets_401_on_audit_logs()
    {
        var response = await _client.GetAsync("/api/admin/audit-logs");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task From_after_to_returns_400()
    {
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);

        var response = await SendAsync(
            HttpMethod.Get,
            "/api/admin/audit-logs?from=2026-12-20T10:00:00Z&to=2026-12-19T10:00:00Z",
            adminToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // Nhiều dòng cùng thời điểm vẫn phải có thứ tự cố định để phân trang không lặp/sót.
    [Fact]
    public async Task Rows_with_same_created_at_are_ordered_by_id_descending()
    {
        var (adminToken, adminId, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);
        var at = DateTimeOffset.UtcNow;
        // Chèn theo thứ tự 2, 1, 3 để thứ tự chèn khác thứ tự Id.
        var ids = new[] { 2, 1, 3 }
            .Select(i => Guid.Parse($"00000000-0000-0000-0000-00000000000{i}"))
            .ToList();
        await using (var seedScope = _factory.Services.CreateAsyncScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            foreach (var id in ids)
            {
                seedDb.AdminAuditLogs.Add(new AdminAuditLog
                {
                    Id = id,
                    ActorUserId = adminId,
                    Action = "category.create",
                    TargetType = "EventCategory",
                    TargetId = id.ToString(),
                    CreatedAt = at
                });
            }
            await seedDb.SaveChangesAsync();
        }

        var seen = new List<Guid>();
        for (var page = 1; page <= 3; page++)
        {
            var items = await ReadJsonAsync(await SendAsync(
                HttpMethod.Get, $"/api/admin/audit-logs?page={page}&pageSize=1", adminToken));
            seen.Add(Assert.Single(items.EnumerateArray()).GetProperty("id").GetGuid());
        }

        Assert.Equal(ids.OrderByDescending(x => x.ToString()), seen);
    }

    // SQLite tình cờ trả đúng thứ tự; SQL Server thì không bảo đảm. Câu SQL
    // phải sắp phụ theo Id để thứ tự cố định trên mọi CSDL.
    [Fact]
    public void Search_query_orders_by_created_at_then_id_descending()
    {
        using var scope = _factory.Services.CreateScope();
        var service = ActivatorUtilities.CreateInstance<AdminAuditLogQueryService>(scope.ServiceProvider);

        var sql = service.BuildQuery(new AdminAuditLogQuery()).ToQueryString();

        Assert.Matches("ORDER BY [^\n]*\"CreatedAt\" DESC, [^\n]*\"Id\" DESC", sql);
    }

    [Fact]
    public async Task Response_has_correlation_id_and_can_filter_by_it()
    {
        var (adminToken, _, _) = await CreateUserAsync("audit-admin", SystemRoles.PlatformAdmin);
        using var create = new HttpRequestMessage(HttpMethod.Post, "/api/event-categories")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { name = "Triển lãm" }), Encoding.UTF8, "application/json")
        };
        create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        create.Headers.Add("X-Correlation-Id", "trace-abc-1");
        Assert.Equal(HttpStatusCode.Created, (await _client.SendAsync(create)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(
            HttpMethod.Post, "/api/event-categories", adminToken, new { name = "Hội thảo" })).StatusCode);

        var filtered = await ReadJsonAsync(await SendAsync(
            HttpMethod.Get, "/api/admin/audit-logs?correlationId=trace-abc-1", adminToken));

        var item = Assert.Single(filtered.EnumerateArray());
        Assert.Equal("trace-abc-1", item.GetProperty("correlationId").GetString());
    }

    [Fact]
    public void Model_has_indexes_for_target_history_and_correlation_lookup()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var indexes = db.Model.FindEntityType(typeof(AdminAuditLog))!.GetIndexes()
            .Select(i => string.Join(",", i.Properties.Select(p => p.Name)))
            .ToList();

        Assert.Contains("TargetType,TargetId,CreatedAt", indexes);
        Assert.Contains("CorrelationId", indexes);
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

    /// <summary>Gọi logger thật rồi thêm một dòng vi phạm khóa ngoại để SaveChanges thất bại.</summary>
    private sealed class SaveBreakingAuditLogger(IAdminAuditLogger inner, EventGoDbContext db)
        : IAdminAuditLogger
    {
        public void Add(
            Guid actorUserId,
            string action,
            string targetType,
            string targetId,
            object? before,
            object? after,
            string? reason = null)
        {
            inner.Add(actorUserId, action, targetType, targetId, before, after, reason);
            db.AdminAuditLogs.Add(new AdminAuditLog
            {
                ActorUserId = Guid.NewGuid(),
                Action = "broken",
                TargetType = "Broken",
                TargetId = "broken"
            });
        }
    }
}
