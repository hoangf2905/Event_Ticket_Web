using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EventGO.Application.Auditing;
using EventGO.Application.Authentication;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// FR10, UC04: khách gửi yêu cầu trở thành Ban tổ chức.
/// FR66, UC21: Admin duyệt hoặc từ chối yêu cầu.
/// </summary>
public sealed class OrganizerApplicationApiTests : IAsyncLifetime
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
    public async Task Submit_requires_authentication()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/organizer-applications",
            ValidBody());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Customer_can_submit_and_see_pending()
    {
        var (token, userId, email) = await CreateUserAsync("applicant");

        var submit = await SendAsync(
            HttpMethod.Post, "/api/organizer-applications", token, ValidBody());

        Assert.Equal(HttpStatusCode.Created, submit.StatusCode);
        var created = await ReadJsonAsync(submit);
        Assert.Equal("Pending", created.GetProperty("status").GetString());
        Assert.Equal(userId, created.GetProperty("userId").GetGuid());
        Assert.Equal(email, created.GetProperty("applicantEmail").GetString());
        Assert.Equal("CLB Âm nhạc HUCE", created.GetProperty("organizationName").GetString());
        Assert.Equal("clb@huce.edu.vn", created.GetProperty("contactEmail").GetString());
        Assert.Equal("0912345678", created.GetProperty("contactPhone").GetString());
        Assert.Equal("Tổ chức đêm nhạc sinh viên", created.GetProperty("description").GetString());

        var mine = await SendAsync(HttpMethod.Get, "/api/organizer-applications/mine", token);
        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        var list = await ReadJsonAsync(mine);
        var item = Assert.Single(list.EnumerateArray());
        Assert.Equal(created.GetProperty("id").GetGuid(), item.GetProperty("id").GetGuid());
        Assert.Equal("Pending", item.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Second_pending_returns_409_with_current_status()
    {
        var (token, _, _) = await CreateUserAsync("applicant");
        var first = await SendAsync(
            HttpMethod.Post, "/api/organizer-applications", token, ValidBody());
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var firstId = (await ReadJsonAsync(first)).GetProperty("id").GetGuid();

        var second = await SendAsync(
            HttpMethod.Post, "/api/organizer-applications", token, ValidBody());

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var body = await ReadJsonAsync(second);
        Assert.Equal(
            "ORGANIZER_APPLICATION_PENDING",
            body.GetProperty("error").GetProperty("code").GetString());
        var application = body.GetProperty("application");
        Assert.Equal(firstId, application.GetProperty("id").GetGuid());
        Assert.Equal("Pending", application.GetProperty("status").GetString());

        var mine = await ReadJsonAsync(
            await SendAsync(HttpMethod.Get, "/api/organizer-applications/mine", token));
        Assert.Single(mine.EnumerateArray());
    }

    [Theory]
    [InlineData(SystemRoles.Organizer)]
    [InlineData(SystemRoles.PlatformAdmin)]
    public async Task Organizer_or_admin_cannot_submit(string role)
    {
        var (token, _, _) = await CreateUserAsync("not-customer", role);

        var response = await SendAsync(
            HttpMethod.Post, "/api/organizer-applications", token, ValidBody());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await ReadJsonAsync(response);
        Assert.Equal(
            "ALREADY_ORGANIZER",
            body.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Invalid_body_returns_400()
    {
        var (token, _, _) = await CreateUserAsync("applicant");

        var missingEmail = await SendAsync(
            HttpMethod.Post,
            "/api/organizer-applications",
            token,
            new
            {
                organizationName = "CLB Âm nhạc HUCE",
                contactPhone = "0912345678",
                description = "Tổ chức đêm nhạc sinh viên"
            });
        Assert.Equal(HttpStatusCode.BadRequest, missingEmail.StatusCode);

        var badEmail = await SendAsync(
            HttpMethod.Post,
            "/api/organizer-applications",
            token,
            new
            {
                organizationName = "CLB Âm nhạc HUCE",
                contactEmail = "khong-phai-email",
                contactPhone = "0912345678",
                description = "Tổ chức đêm nhạc sinh viên"
            });
        Assert.Equal(HttpStatusCode.BadRequest, badEmail.StatusCode);

        var mine = await ReadJsonAsync(
            await SendAsync(HttpMethod.Get, "/api/organizer-applications/mine", token));
        Assert.Empty(mine.EnumerateArray());
    }

    [Fact]
    public async Task Non_admin_cannot_list_or_review()
    {
        var (customerToken, _, _) = await CreateUserAsync("applicant");
        var applicationId = await SubmitAsync(customerToken);
        var (organizerToken, _, _) = await CreateUserAsync("organizer", SystemRoles.Organizer);

        foreach (var token in new[] { customerToken, organizerToken })
        {
            var list = await SendAsync(HttpMethod.Get, "/api/admin/organizer-applications", token);
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);

            var approve = await SendAsync(
                HttpMethod.Post, $"/api/admin/organizer-applications/{applicationId}/approve", token, new { });
            Assert.Equal(HttpStatusCode.Forbidden, approve.StatusCode);

            var reject = await SendAsync(
                HttpMethod.Post,
                $"/api/admin/organizer-applications/{applicationId}/reject",
                token,
                new { note = "Không hợp lệ" });
            Assert.Equal(HttpStatusCode.Forbidden, reject.StatusCode);
        }

        Assert.Equal("Pending", (await GetMineSingleAsync(customerToken)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Admin_lists_pending_by_default_and_rejects_bad_status()
    {
        var (firstToken, _, _) = await CreateUserAsync("first");
        var firstId = await SubmitAsync(firstToken);
        var (secondToken, _, _) = await CreateUserAsync("second");
        var secondId = await SubmitAsync(secondToken);
        var (adminToken, _, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);

        var approve = await SendAsync(
            HttpMethod.Post, $"/api/admin/organizer-applications/{secondId}/approve", adminToken, new { });
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);

        var pending = await ReadJsonAsync(
            await SendAsync(HttpMethod.Get, "/api/admin/organizer-applications", adminToken));
        Assert.Equal(firstId, Assert.Single(pending.EnumerateArray()).GetProperty("id").GetGuid());

        var approved = await ReadJsonAsync(
            await SendAsync(HttpMethod.Get, "/api/admin/organizer-applications?status=approved", adminToken));
        Assert.Equal(secondId, Assert.Single(approved.EnumerateArray()).GetProperty("id").GetGuid());

        foreach (var bad in new[] { "bogus", "5", "1" })
        {
            var response = await SendAsync(
                HttpMethod.Get, $"/api/admin/organizer-applications?status={bad}", adminToken);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        var missing = await SendAsync(
            HttpMethod.Post, $"/api/admin/organizer-applications/{Guid.NewGuid()}/approve", adminToken, new { });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(
            "ORGANIZER_APPLICATION_NOT_FOUND",
            (await ReadJsonAsync(missing)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Approve_grants_organizer_role_effective_after_refresh()
    {
        var (customerToken, customerId, customerEmail, refreshToken) = await CreateUserWithRefreshAsync("applicant");
        var applicationId = await SubmitAsync(customerToken);
        var (adminToken, adminId, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);

        var beforeApproval = await SendAsync(
            HttpMethod.Post, "/api/organizations", customerToken, OrganizationBody());
        Assert.Equal(HttpStatusCode.Forbidden, beforeApproval.StatusCode);

        var approve = await SendAsync(
            HttpMethod.Post,
            $"/api/admin/organizer-applications/{applicationId}/approve",
            adminToken,
            new { note = "  Hồ sơ đầy đủ  " });
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        var approved = await ReadJsonAsync(approve);
        Assert.Equal("Approved", approved.GetProperty("status").GetString());
        Assert.Equal("Hồ sơ đầy đủ", approved.GetProperty("reviewNote").GetString());
        Assert.NotEqual(JsonValueKind.Null, approved.GetProperty("reviewedAt").ValueKind);

        // UC22 bước 6: vai mới có hiệu lực từ lần làm mới token kế tiếp.
        var refresh = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { refreshToken });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var newToken = (await ReadJsonAsync(refresh)).GetProperty("accessToken").GetString()!;

        var createOrganization = await SendAsync(
            HttpMethod.Post, "/api/organizations", newToken, OrganizationBody());
        Assert.Equal(HttpStatusCode.Created, createOrganization.StatusCode);

        var notification = Assert.Single(_factory.OrganizerApplicationNotifier.Notifications);
        Assert.Equal(applicationId, notification.Id);
        Assert.Equal("Approved", notification.Status);
        Assert.Equal(customerEmail, notification.ApplicantEmail);

        await using var scope = _factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(customerId.ToString());
        Assert.Equal([SystemRoles.Organizer], await userManager.GetRolesAsync(user!));

        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var log = Assert.Single(await db.AdminAuditLogs.ToListAsync());
        Assert.Equal(AdminAuditActions.OrganizerApplicationApprove, log.Action);
        Assert.Equal(AdminAuditTargets.OrganizerApplication, log.TargetType);
        Assert.Equal(applicationId.ToString(), log.TargetId);
        Assert.Equal(adminId, log.ActorUserId);
        Assert.Contains("\"Pending\"", log.BeforeJson);
        Assert.Contains("\"Customer\"", log.BeforeJson);
        Assert.Contains("\"Approved\"", log.AfterJson);
        Assert.Contains("\"Organizer\"", log.AfterJson);
        Assert.DoesNotContain("\"Customer\"", log.AfterJson);
    }

    [Fact]
    public async Task Reject_requires_note()
    {
        var (customerToken, _, _) = await CreateUserAsync("applicant");
        var applicationId = await SubmitAsync(customerToken);
        var (adminToken, _, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);

        foreach (object body in new object[] { new { }, new { note = "   " } })
        {
            var reject = await SendAsync(
                HttpMethod.Post, $"/api/admin/organizer-applications/{applicationId}/reject", adminToken, body);
            Assert.Equal(HttpStatusCode.BadRequest, reject.StatusCode);
            Assert.Equal(
                "NOTE_REQUIRED",
                (await ReadJsonAsync(reject)).GetProperty("error").GetProperty("code").GetString());
        }

        Assert.Equal("Pending", (await GetMineSingleAsync(customerToken)).GetProperty("status").GetString());
        Assert.Empty(_factory.OrganizerApplicationNotifier.Notifications);
    }

    [Fact]
    public async Task Rejected_user_sees_reason_and_can_submit_again()
    {
        var (customerToken, customerId, _) = await CreateUserAsync("applicant");
        var applicationId = await SubmitAsync(customerToken);
        var (adminToken, adminId, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);

        var reject = await SendAsync(
            HttpMethod.Post,
            $"/api/admin/organizer-applications/{applicationId}/reject",
            adminToken,
            new { note = "Thiếu thông tin liên hệ của tổ chức" });
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
        Assert.Equal("Rejected", (await ReadJsonAsync(reject)).GetProperty("status").GetString());

        var mine = await GetMineSingleAsync(customerToken);
        Assert.Equal("Rejected", mine.GetProperty("status").GetString());
        Assert.Equal("Thiếu thông tin liên hệ của tổ chức", mine.GetProperty("reviewNote").GetString());

        var notification = Assert.Single(_factory.OrganizerApplicationNotifier.Notifications);
        Assert.Equal("Rejected", notification.Status);
        Assert.Equal("Thiếu thông tin liên hệ của tổ chức", notification.ReviewNote);

        var again = await SendAsync(HttpMethod.Post, "/api/organizer-applications", customerToken, ValidBody());
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        var list = (await ReadJsonAsync(
            await SendAsync(HttpMethod.Get, "/api/organizer-applications/mine", customerToken)))
            .EnumerateArray().ToList();
        Assert.Equal(2, list.Count);
        Assert.Equal("Pending", list[0].GetProperty("status").GetString());
        Assert.Equal("Rejected", list[1].GetProperty("status").GetString());

        await using var scope = _factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(customerId.ToString());
        Assert.Equal([SystemRoles.Customer], await userManager.GetRolesAsync(user!));

        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var log = Assert.Single(await db.AdminAuditLogs.ToListAsync());
        Assert.Equal(AdminAuditActions.OrganizerApplicationReject, log.Action);
        Assert.Equal(adminId, log.ActorUserId);
        Assert.Equal("Thiếu thông tin liên hệ của tổ chức", log.Reason);
    }

    [Fact]
    public async Task Reviewing_twice_returns_409_already_reviewed()
    {
        var (customerToken, _, _) = await CreateUserAsync("applicant");
        var applicationId = await SubmitAsync(customerToken);
        var (adminToken, _, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);
        var (otherAdminToken, _, _) = await CreateUserAsync("other-admin", SystemRoles.PlatformAdmin);

        var first = await SendAsync(
            HttpMethod.Post, $"/api/admin/organizer-applications/{applicationId}/approve", adminToken, new { });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var approveAgain = await SendAsync(
            HttpMethod.Post, $"/api/admin/organizer-applications/{applicationId}/approve", otherAdminToken, new { });
        var rejectAfter = await SendAsync(
            HttpMethod.Post,
            $"/api/admin/organizer-applications/{applicationId}/reject",
            otherAdminToken,
            new { note = "Muộn" });

        foreach (var response in new[] { approveAgain, rejectAfter })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var body = await ReadJsonAsync(response);
            Assert.Equal(
                "ORGANIZER_APPLICATION_ALREADY_REVIEWED",
                body.GetProperty("error").GetProperty("code").GetString());
            Assert.Equal("Yêu cầu đã được Admin khác xử lý.", body.GetProperty("message").GetString());
        }

        Assert.Equal("Approved", (await GetMineSingleAsync(customerToken)).GetProperty("status").GetString());
        Assert.Single(_factory.OrganizerApplicationNotifier.Notifications);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(1, await db.AdminAuditLogs.CountAsync());
    }

    [Fact]
    public async Task Approve_does_not_demote_platform_admin()
    {
        var (customerToken, customerId, _) = await CreateUserAsync("applicant");
        var applicationId = await SubmitAsync(customerToken);
        var (adminToken, _, _) = await CreateUserAsync("admin", SystemRoles.PlatformAdmin);

        // Trong lúc chờ duyệt, người nộp được cấp vai Admin.
        await using (var setupScope = _factory.Services.CreateAsyncScope())
        {
            var setupUsers = setupScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var applicant = await setupUsers.FindByIdAsync(customerId.ToString());
            Assert.True((await setupUsers.RemoveFromRoleAsync(applicant!, SystemRoles.Customer)).Succeeded);
            Assert.True((await setupUsers.AddToRoleAsync(applicant!, SystemRoles.PlatformAdmin)).Succeeded);
        }

        var approve = await SendAsync(
            HttpMethod.Post, $"/api/admin/organizer-applications/{applicationId}/approve", adminToken, new { });

        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);
        Assert.Equal(
            "ALREADY_ORGANIZER",
            (await ReadJsonAsync(approve)).GetProperty("error").GetProperty("code").GetString());

        await using var scope = _factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(customerId.ToString());
        Assert.Equal([SystemRoles.PlatformAdmin], await userManager.GetRolesAsync(user!));

        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var application = await db.OrganizerApplications.SingleAsync(x => x.Id == applicationId);
        Assert.Equal(EventGO.Domain.Enums.OrganizerApplicationStatus.Pending, application.Status);
        Assert.Equal(0, await db.AdminAuditLogs.CountAsync());
        Assert.Empty(_factory.OrganizerApplicationNotifier.Notifications);
    }

    private static object OrganizationBody() => new
    {
        name = "CLB Âm nhạc HUCE",
        description = "Tổ chức đêm nhạc sinh viên",
        contactEmail = "clb@huce.edu.vn",
        contactPhone = "0912345678",
        address = "55 Giải Phóng, Hà Nội"
    };

    private async Task<Guid> SubmitAsync(string token)
    {
        var submit = await SendAsync(HttpMethod.Post, "/api/organizer-applications", token, ValidBody());
        Assert.Equal(HttpStatusCode.Created, submit.StatusCode);
        return (await ReadJsonAsync(submit)).GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> GetMineSingleAsync(string token)
    {
        var mine = await ReadJsonAsync(
            await SendAsync(HttpMethod.Get, "/api/organizer-applications/mine", token));
        return Assert.Single(mine.EnumerateArray());
    }

    private async Task<(string Token, Guid UserId, string Email, string RefreshToken)> CreateUserWithRefreshAsync(
        string prefix)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";
        var user = await _factory.CreateUserAsync(email, ValidPassword);
        var login = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = ValidPassword });
        login.EnsureSuccessStatusCode();
        var body = await ReadJsonAsync(login);
        return (
            body.GetProperty("accessToken").GetString()!,
            user.Id,
            email,
            body.GetProperty("refreshToken").GetString()!);
    }

    private static object ValidBody() => new
    {
        organizationName = "CLB Âm nhạc HUCE",
        contactEmail = "clb@huce.edu.vn",
        contactPhone = "0912345678",
        description = "Tổ chức đêm nhạc sinh viên"
    };

    private async Task<(string Token, Guid UserId, string Email)> CreateUserAsync(
        string prefix,
        string role = SystemRoles.Customer)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";
        var user = await _factory.CreateUserAsync(email, ValidPassword, role: role);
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
