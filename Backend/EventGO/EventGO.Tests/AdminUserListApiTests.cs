using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EventGO.Application.Authentication;
using Xunit;

namespace EventGO.Tests;

public sealed class AdminUserListApiTests : IAsyncLifetime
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
    public async Task List_requires_platform_admin()
    {
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await _client.GetAsync("/api/platform-admin/users/list")).StatusCode);

        var customerToken = await CreateAndLoginAsync("cust", SystemRoles.Customer);
        using var response = await SendGetAsync("/api/platform-admin/users/list", customerToken);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task List_returns_all_users_without_sensitive_fields_and_supports_filters()
    {
        var adminEmail = UniqueEmail("admin");
        var adminToken = await CreateAndLoginAsync(adminEmail, SystemRoles.PlatformAdmin);
        var customerEmail = UniqueEmail("khach");
        var customer = await _factory.CreateUserAsync(customerEmail, ValidPassword);
        var organizerEmail = UniqueEmail("btc");
        await _factory.CreateUserAsync(organizerEmail, ValidPassword, role: SystemRoles.Organizer);

        // Khóa tài khoản khách để kiểm tra bộ lọc isActive.
        using var lockReq = new HttpRequestMessage(
            HttpMethod.Put,
            $"/api/platform-admin/users/{customer.Id}/status")
        {
            Content = JsonContent.Create(new { isActive = false })
        };
        lockReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        using var lockResp = await _client.SendAsync(lockReq);
        Assert.Equal(HttpStatusCode.OK, lockResp.StatusCode);
        var lockedJson = await lockResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(lockedJson.GetProperty("isActive").GetBoolean());

        // Lấy toàn bộ danh sách (không lộ passwordHash/securityStamp/concurrencyStamp).
        using var allResp = await SendGetAsync("/api/platform-admin/users/list?page=1&pageSize=20", adminToken);
        Assert.Equal(HttpStatusCode.OK, allResp.StatusCode);
        Assert.True(allResp.Headers.TryGetValues("X-Total-Count", out var totalHeaders));
        Assert.Equal("3", Assert.Single(totalHeaders));

        var raw = await allResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("concurrencyStamp", raw, StringComparison.OrdinalIgnoreCase);

        var allItems = JsonSerializer.Deserialize<JsonElement>(raw);
        Assert.Equal(3, allItems.GetArrayLength());

        // Lọc theo role.
        using var roleResp = await SendGetAsync("/api/platform-admin/users/list?role=Organizer", adminToken);
        Assert.Equal(HttpStatusCode.OK, roleResp.StatusCode);
        var roleItems = await roleResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, roleItems.GetArrayLength());
        Assert.Equal(organizerEmail, roleItems[0].GetProperty("email").GetString());

        // Lọc theo isActive.
        using var inactiveResp = await SendGetAsync("/api/platform-admin/users/list?isActive=false", adminToken);
        Assert.Equal(HttpStatusCode.OK, inactiveResp.StatusCode);
        var inactiveItems = await inactiveResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, inactiveItems.GetArrayLength());
        Assert.Equal(customerEmail, inactiveItems[0].GetProperty("email").GetString());

        // Lọc theo search.
        using var searchResp = await SendGetAsync(
            $"/api/platform-admin/users/list?search={Uri.EscapeDataString("khach")}",
            adminToken);
        Assert.Equal(HttpStatusCode.OK, searchResp.StatusCode);
        var searchItems = await searchResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, searchItems.GetArrayLength());
        Assert.Equal(customerEmail, searchItems[0].GetProperty("email").GetString());

        // Phân trang pageSize=2 -> trang 1 có 2 user, trang 2 có 1 user, tổng vẫn là 3.
        using var page1Resp = await SendGetAsync("/api/platform-admin/users/list?page=1&pageSize=2", adminToken);
        Assert.Equal(2, (await page1Resp.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength());
        Assert.Equal("3", Assert.Single(page1Resp.Headers.GetValues("X-Total-Count")));
        using var page2Resp = await SendGetAsync("/api/platform-admin/users/list?page=2&pageSize=2", adminToken);
        Assert.Equal(1, (await page2Resp.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength());
        Assert.Equal("3", Assert.Single(page2Resp.Headers.GetValues("X-Total-Count")));
    }

    [Fact]
    public async Task List_rejects_invalid_role()
    {
        var adminToken = await CreateAndLoginAsync("admin-bad-role", SystemRoles.PlatformAdmin);
        using var resp = await SendGetAsync("/api/platform-admin/users/list?role=SuperHacker", adminToken);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    private async Task<HttpResponseMessage> SendGetAsync(string url, string token)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(req);
    }

    private async Task<string> CreateAndLoginAsync(string emailOrPrefix, string role)
    {
        var email = emailOrPrefix.Contains('@') ? emailOrPrefix : UniqueEmail(emailOrPrefix);
        await _factory.CreateUserAsync(email, ValidPassword, role: role);
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = ValidPassword });
        login.EnsureSuccessStatusCode();
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("accessToken").GetString()!;
    }

    private static string UniqueEmail(string prefix) =>
        $"{prefix}-{Guid.NewGuid():N}@example.com";
}
