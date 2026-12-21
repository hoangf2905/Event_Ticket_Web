using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Authentication;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EventGO.Tests;

public sealed class AuthorizationHardeningTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private readonly AuthApiFactory _factory = new();
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _client = _factory.CreateClient();
        await _factory.InitializeDatabaseAsync();

        // Seed vé cần Order/Reservation/TicketType đầy đủ; tắt kiểm tra
        // khóa ngoại để seed gọn. Unique index vẫn được SQLite kiểm tra.
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        await dbContext.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    // Soát vé và phân công nhân viên: xem CheckInApiTests, EventStaffApiTests.

    [Fact]
    public async Task Endpoints_require_authentication_by_default()
    {
        // Không có endpoint nào khớp: fallback policy vẫn yêu cầu đăng nhập.
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await _client.GetAsync("/api/not-a-real-endpoint")).StatusCode);

        // Endpoint [AllowAnonymous] vẫn công khai.
        var register = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new
            {
                fullName = "Fallback Test",
                email = UniqueEmail("fallback"),
                password = ValidPassword,
                confirmPassword = ValidPassword
            });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
    }

    [Fact]
    public async Task Admin_can_look_up_user_by_email()
    {
        var (_, adminToken) = await CreateAdminAsync("admin-lookup");
        var email = UniqueEmail("lookup-target");
        var target = await _factory.CreateUserAsync(email, ValidPassword);
        var customerToken = await LoginAsync(email);

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await SendAsync(
                HttpMethod.Get,
                $"/api/platform-admin/users?email={email}",
                customerToken)).StatusCode);

        var found = await SendAsync(
            HttpMethod.Get,
            $"/api/platform-admin/users?email={email.ToUpperInvariant()}",
            adminToken);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        var body = await ReadJsonAsync(found);
        Assert.Equal(target.Id, body.GetProperty("id").GetGuid());
        Assert.True(body.GetProperty("isActive").GetBoolean());
        Assert.Equal(
            [SystemRoles.Customer],
            body.GetProperty("systemRoles").EnumerateArray().Select(x => x.GetString()));

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await SendAsync(
                HttpMethod.Get,
                $"/api/platform-admin/users?email={UniqueEmail("missing")}",
                adminToken)).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await SendAsync(
                HttpMethod.Get,
                "/api/platform-admin/users?email=not-an-email",
                adminToken)).StatusCode);
    }

    // ───────────────────── Quản lý thành viên ─────────────────────

    [Fact]
    public async Task Only_owner_manages_members_and_ownership_transfer_keeps_one_owner()
    {
        var org = await CreateOrganizationWithStaffAsync();
        var (managerToken, managerMemberId) = await AddMemberAsync(
            org.OrganizationId,
            org.OwnerToken,
            role: (int)OrganizationMemberRole.Manager);

        // Manager không được đổi vai trò hay chuyển quyền.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await ChangeRoleAsync(managerToken, org.OrganizationId, org.StaffMemberId, 2)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await TransferAsync(managerToken, org.OrganizationId, managerMemberId)).StatusCode);

        // Owner không đổi được thành Owner qua đổi vai trò, không khóa được Owner.
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await ChangeRoleAsync(org.OwnerToken, org.OrganizationId, org.StaffMemberId, 1)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await ChangeRoleAsync(org.OwnerToken, org.OrganizationId, org.OwnerMemberId, 3)).StatusCode);

        // BR13: nhân viên vai Khách hàng chưa lên Manager được khi chưa được duyệt làm BTC.
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await ChangeRoleAsync(org.OwnerToken, org.OrganizationId, org.StaffMemberId, 2)).StatusCode);
        await GrantOrganizerAsync(org.StaffMemberId);
        Assert.Equal(
            HttpStatusCode.OK,
            (await ChangeRoleAsync(org.OwnerToken, org.OrganizationId, org.StaffMemberId, 2)).StatusCode);

        // Không chuyển quyền cho chính mình hoặc thành viên tổ chức khác.
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await TransferAsync(org.OwnerToken, org.OrganizationId, org.OwnerMemberId)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await TransferAsync(org.OwnerToken, org.OrganizationId, Guid.NewGuid())).StatusCode);

        var transfer = await TransferAsync(org.OwnerToken, org.OrganizationId, managerMemberId);
        Assert.Equal(HttpStatusCode.OK, transfer.StatusCode);
        Assert.Equal("Owner", (await ReadJsonAsync(transfer)).GetProperty("role").GetString());

        // Owner cũ thành Manager và mất quyền quản lý thành viên.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await ChangeRoleAsync(org.OwnerToken, org.OrganizationId, org.StaffMemberId, 3)).StatusCode);
        Assert.Equal(
            HttpStatusCode.OK,
            (await ChangeRoleAsync(managerToken, org.OrganizationId, org.StaffMemberId, 3)).StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var owners = await dbContext.OrganizationMembers
            .Where(x => x.OrganizationId == org.OrganizationId
                && x.Role == OrganizationMemberRole.Owner
                && x.IsActive)
            .Select(x => x.Id)
            .ToListAsync();
        Assert.Equal([managerMemberId], owners);
    }

    [Fact]
    public async Task Database_rejects_second_active_owner()
    {
        var org = await CreateOrganizationWithStaffAsync();

        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var staff = await dbContext.OrganizationMembers.SingleAsync(x => x.Id == org.StaffMemberId);
        staff.Role = OrganizationMemberRole.Owner;

        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
    }

    // ───────────────────── Tạo tổ chức: chỉ Organizer ─────────────────────

    [Fact]
    public async Task Only_organizer_granted_by_admin_can_create_organization()
    {
        var (_, adminToken) = await CreateAdminAsync("admin-organizer");
        var email = UniqueEmail("future-organizer");
        var user = await _factory.CreateUserAsync(email, ValidPassword);
        var customerToken = await LoginAsync(email);

        // Customer không được tạo tổ chức.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await CreateOrganizationAsync(customerToken)).StatusCode);

        // PlatformAdmin cũng không: quyền quản trị không bao gồm làm ban tổ chức.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await CreateOrganizationAsync(adminToken)).StatusCode);

        // Vai trò không tồn tại bị từ chối.
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await SendAsync(
                HttpMethod.Put,
                $"/api/platform-admin/users/{user.Id}/system-role",
                adminToken,
                new { role = "SuperOrganizer" })).StatusCode);

        var granted = await SendAsync(
            HttpMethod.Put,
            $"/api/platform-admin/users/{user.Id}/system-role",
            adminToken,
            new { role = "organizer" });
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        Assert.Equal(
            [SystemRoles.Organizer],
            (await ReadJsonAsync(granted)).GetProperty("systemRoles")
                .EnumerateArray()
                .Select(x => x.GetString()));

        // Đổi vai trò làm token cũ hết hiệu lực; đăng nhập lại để nhận claim mới.
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await CreateOrganizationAsync(customerToken)).StatusCode);
        var organizerToken = await LoginAsync(email);
        var created = await CreateOrganizationAsync(organizerToken);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var organizationId = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        // Organizer vẫn đặt vé được như khách hàng (chỉ cần đăng nhập).
        Assert.Equal(
            HttpStatusCode.OK,
            (await SendAsync(HttpMethod.Get, "/api/tickets/mine", organizerToken)).StatusCode);

        // Bị thu hồi Organizer: không tạo thêm tổ chức, không xem/sửa dữ liệu tổ chức
        // (BR12, BR13), nhưng tư cách Owner vẫn còn để khôi phục khi được duyệt lại.
        await SendAsync(
            HttpMethod.Put,
            $"/api/platform-admin/users/{user.Id}/system-role",
            adminToken,
            new { role = SystemRoles.Customer });
        var revokedToken = await LoginAsync(email);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await CreateOrganizationAsync(revokedToken)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await SendAsync(HttpMethod.Get, $"/api/organizations/{organizationId}", revokedToken)).StatusCode);
        var stillOwner = await SendAsync(HttpMethod.Get, "/api/organizations/mine", revokedToken);
        Assert.Equal(HttpStatusCode.OK, stillOwner.StatusCode);
        var membership = Assert.Single((await ReadJsonAsync(stillOwner)).EnumerateArray());
        Assert.Equal(organizationId, membership.GetProperty("id").GetGuid());
        Assert.Equal("Owner", membership.GetProperty("myRole").GetString());
    }

    // ───────────────────── Platform Admin ─────────────────────

    [Fact]
    public async Task Admin_whose_role_was_revoked_concurrently_cannot_act()
    {
        var (adminA, adminAToken) = await CreateAdminAsync("admin-a");
        var (adminB, _) = await CreateAdminAsync("admin-b");

        // Mô phỏng tranh chấp: B vừa hạ quyền A, nhưng JWT của A
        // vẫn còn hiệu lực trong khoảnh khắc đó (stamp chưa đổi).
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            var adminRoleId = await dbContext.Roles
                .Where(x => x.Name == SystemRoles.PlatformAdmin)
                .Select(x => x.Id)
                .SingleAsync();
            await dbContext.UserRoles
                .Where(x => x.UserId == adminA && x.RoleId == adminRoleId)
                .ExecuteDeleteAsync();
        }

        var response = await SendAsync(
            HttpMethod.Put,
            $"/api/platform-admin/users/{adminB}/system-role",
            adminAToken,
            new { role = SystemRoles.Customer });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        await using var verifyScope = _factory.Services.CreateAsyncScope();
        var userManager = verifyScope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();
        var b = await userManager.FindByIdAsync(adminB.ToString());
        Assert.True(await userManager.IsInRoleAsync(b!, SystemRoles.PlatformAdmin));
    }

    [Fact]
    public async Task Admin_cannot_deactivate_organization_owner_until_ownership_moves()
    {
        var (_, adminToken) = await CreateAdminAsync("admin-owner-check");
        var org = await CreateOrganizationWithStaffAsync();

        var blocked = await SendAsync(
            HttpMethod.Put,
            $"/api/platform-admin/users/{org.OwnerId}/status",
            adminToken,
            new { isActive = false });
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        // BR13: Owner mới phải là tài khoản Ban tổ chức.
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await TransferAsync(org.OwnerToken, org.OrganizationId, org.StaffMemberId)).StatusCode);
        await GrantOrganizerAsync(org.StaffMemberId);
        Assert.Equal(
            HttpStatusCode.OK,
            (await TransferAsync(org.OwnerToken, org.OrganizationId, org.StaffMemberId)).StatusCode);

        var allowed = await SendAsync(
            HttpMethod.Put,
            $"/api/platform-admin/users/{org.OwnerId}/status",
            adminToken,
            new { isActive = false });
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task Bootstrapper_grants_first_admin_only_when_none_exists()
    {
        var firstEmail = UniqueEmail("bootstrap-first");
        var first = await _factory.CreateUserAsync(firstEmail, ValidPassword);
        await RunBootstrapperAsync(firstEmail);
        Assert.True(await IsAdminAsync(first.Id));

        // Đã có Admin → không cấp thêm cho email khác.
        var secondEmail = UniqueEmail("bootstrap-second");
        var second = await _factory.CreateUserAsync(secondEmail, ValidPassword);
        await RunBootstrapperAsync(secondEmail);
        Assert.False(await IsAdminAsync(second.Id));
    }

    // ───────────────────────── Helpers ─────────────────────────

    private sealed record OrganizationSetup(
        Guid OrganizationId,
        Guid OwnerId,
        Guid OwnerMemberId,
        string OwnerToken,
        Guid StaffMemberId,
        string StaffToken);

    private async Task<OrganizationSetup> CreateOrganizationWithStaffAsync()
    {
        var ownerEmail = UniqueEmail("owner");
        var owner = await _factory.CreateUserAsync(
            ownerEmail,
            ValidPassword,
            role: SystemRoles.Organizer);
        var ownerToken = await LoginAsync(ownerEmail);

        var created = await CreateOrganizationAsync(ownerToken);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var organizationId = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        var (staffToken, staffMemberId) = await AddMemberAsync(
            organizationId,
            ownerToken,
            role: (int)OrganizationMemberRole.Staff);

        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var ownerMemberId = await dbContext.OrganizationMembers
            .Where(x => x.OrganizationId == organizationId && x.UserId == owner.Id)
            .Select(x => x.Id)
            .SingleAsync();

        return new(organizationId, owner.Id, ownerMemberId, ownerToken, staffMemberId, staffToken);
    }

    /// <summary>Admin duyệt thành viên làm Ban tổ chức (đổi vai Customer → Organizer).</summary>
    private async Task GrantOrganizerAsync(Guid memberId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var userId = await dbContext.OrganizationMembers
            .Where(x => x.Id == memberId)
            .Select(x => x.UserId)
            .SingleAsync();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        Assert.True((await userManager.RemoveFromRoleAsync(user!, SystemRoles.Customer)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user!, SystemRoles.Organizer)).Succeeded);
    }

    private Task<HttpResponseMessage> CreateOrganizationAsync(string token) =>
        SendAsync(
            HttpMethod.Post,
            "/api/organizations",
            token,
            new
            {
                name = "Authorization Org",
                contactEmail = UniqueEmail("org"),
                contactPhone = "0900000000",
                address = "Ho Chi Minh City"
            });

    private async Task<(string Token, Guid MemberId)> AddMemberAsync(
        Guid organizationId,
        string ownerToken,
        int role)
    {
        var email = UniqueEmail("member");
        // BR13: Manager phải là tài khoản Ban tổ chức; Staff là tài khoản thường.
        await _factory.CreateUserAsync(
            email,
            ValidPassword,
            role: role == (int)OrganizationMemberRole.Staff ? SystemRoles.Customer : SystemRoles.Organizer);
        var added = await SendAsync(
            HttpMethod.Post,
            $"/api/organizations/{organizationId}/members",
            ownerToken,
            new { email, role });
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var memberId = (await ReadJsonAsync(added)).GetProperty("id").GetGuid();
        return (await LoginAsync(email), memberId);
    }

    private async Task<(Guid UserId, string Token)> CreateAdminAsync(string prefix)
    {
        var email = UniqueEmail(prefix);
        var user = await _factory.CreateUserAsync(
            email,
            ValidPassword,
            role: SystemRoles.PlatformAdmin);
        return (user.Id, await LoginAsync(email));
    }

    private async Task RunBootstrapperAsync(string email)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [PlatformAdminBootstrapper.ConfigurationKey] = email
            })
            .Build();
        var bootstrapper = new PlatformAdminBootstrapper(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            configuration,
            NullLogger<PlatformAdminBootstrapper>.Instance);
        await bootstrapper.StartAsync(CancellationToken.None);
    }

    private async Task<bool> IsAdminAsync(Guid userId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        return await userManager.IsInRoleAsync(user!, SystemRoles.PlatformAdmin);
    }

    private async Task<string> CreateUserAndLoginAsync(string prefix)
    {
        var email = UniqueEmail(prefix);
        await _factory.CreateUserAsync(email, ValidPassword);
        return await LoginAsync(email);
    }

    private Task<HttpResponseMessage> ChangeRoleAsync(
        string token,
        Guid organizationId,
        Guid memberId,
        int role) =>
        SendAsync(
            HttpMethod.Put,
            $"/api/organizations/{organizationId}/members/{memberId}/role",
            token,
            new { role });

    private Task<HttpResponseMessage> TransferAsync(
        string token,
        Guid organizationId,
        Guid newOwnerMemberId) =>
        SendAsync(
            HttpMethod.Post,
            $"/api/organizations/{organizationId}/transfer-ownership",
            token,
            new { newOwnerMemberId });

    private async Task<string> LoginAsync(string email)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = ValidPassword });
        response.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(response)).GetProperty("accessToken").GetString()!;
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
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static string UniqueEmail(string prefix) =>
        $"{prefix}-{Guid.NewGuid():N}@example.com";
}
