using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// Đăng ký / đăng nhập bằng Google và Facebook (luồng chuyển trang OAuth).
/// Google tự nối vào tài khoản cùng email; Facebook không tự nối.
/// </summary>
public sealed class ExternalLoginApiTests : IAsyncLifetime
{
    private const string Password = "Valid!Pass123";

    private readonly AuthApiFactory _factory = new(externalLogin: true);
    private HttpClient _client = null!;

    private FakeExternalProviderHandler Providers => _factory.ExternalProviders;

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
    public async Task Providers_lists_only_configured_providers_without_secrets()
    {
        var response = await _client.GetAsync("/api/auth/external/providers");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(FakeExternalProviderHandler.GoogleSecret, raw);
        Assert.DoesNotContain(FakeExternalProviderHandler.FacebookSecret, raw);

        var items = JsonSerializer.Deserialize<JsonElement>(raw).EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        var google = items.Single(x => x.GetProperty("provider").GetString() == "google")
            .GetProperty("authorizationUrl").GetString()!;
        Assert.StartsWith("https://accounts.google.com/o/oauth2/v2/auth?", google);
        Assert.Contains("client_id=" + Uri.EscapeDataString(FakeExternalProviderHandler.GoogleClientId), google);
        Assert.Contains("redirect_uri=https%3A%2F%2Feventgo.test%2Fauth%2Fcallback%2Fgoogle", google);
        Assert.Contains("response_type=code", google);
        Assert.Contains("scope=openid%20email%20profile", google);
        Assert.DoesNotContain("state=", google);

        var facebook = items.Single(x => x.GetProperty("provider").GetString() == "facebook")
            .GetProperty("authorizationUrl").GetString()!;
        Assert.StartsWith("https://www.facebook.com/v23.0/dialog/oauth?", facebook);
        Assert.Contains("client_id=" + FakeExternalProviderHandler.FacebookAppId, facebook);
        Assert.Contains("redirect_uri=https%3A%2F%2Feventgo.test%2Fauth%2Fcallback%2Ffacebook", facebook);
        Assert.Contains("scope=email", facebook);

        await using var plain = new AuthApiFactory();
        using var plainClient = plain.CreateClient();
        await plain.InitializeDatabaseAsync();
        var none = await plainClient.GetFromJsonAsync<JsonElement>("/api/auth/external/providers");
        Assert.Equal(0, none.GetArrayLength());
    }

    [Fact]
    public async Task Unknown_or_unconfigured_provider_is_404()
    {
        Providers.AddGoogle("code-x", "sub-x", UniqueEmail("x"));
        await AssertErrorAsync(await SignInAsync("apple", "code-x"), HttpStatusCode.NotFound, "EXTERNAL_PROVIDER_UNAVAILABLE");

        await using var plain = new AuthApiFactory();
        using var plainClient = plain.CreateClient();
        await plain.InitializeDatabaseAsync();
        var response = await plainClient.PostAsJsonAsync("/api/auth/external/google", new { code = "code-x" });
        await AssertErrorAsync(response, HttpStatusCode.NotFound, "EXTERNAL_PROVIDER_UNAVAILABLE");
    }

    [Fact]
    public async Task Google_new_email_creates_confirmed_customer_and_signs_in()
    {
        var email = UniqueEmail("google-new");
        Providers.AddGoogle("code-new", "google-sub-1", email, name: "Nguyễn Văn A");

        var response = await SignInAsync("google", "code-new");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrEmpty(body.GetProperty("accessToken").GetString()));
        Assert.False(string.IsNullOrEmpty(body.GetProperty("refreshToken").GetString()));
        Assert.Equal(email, body.GetProperty("user").GetProperty("email").GetString());
        Assert.Equal("Nguyễn Văn A", body.GetProperty("user").GetProperty("fullName").GetString());

        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(email);
        Assert.NotNull(user);
        Assert.True(user.EmailConfirmed);
        Assert.False(await users.HasPasswordAsync(user));
        Assert.Equal([SystemRoles.Customer], await users.GetRolesAsync(user));
        var login = Assert.Single(await users.GetLoginsAsync(user));
        Assert.Equal("Google", login.LoginProvider);
        Assert.Equal("google-sub-1", login.ProviderKey);

        var post = Providers.Requests.Single(x => x.Method == HttpMethod.Post);
        Assert.Contains("code=code-new", post.Body);
    }

    [Fact]
    public async Task Second_sign_in_uses_existing_link()
    {
        var email = UniqueEmail("google-link");
        Providers.AddGoogle("code-1", "google-sub-2", email);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync("google", "code-1")).StatusCode);

        // Cùng tài khoản Google (sub) nhưng đổi email: vẫn vào tài khoản cũ.
        Providers.AddGoogle("code-2", "google-sub-2", UniqueEmail("renamed"));
        var response = await SignInAsync("google", "code-2");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(email, body.GetProperty("user").GetProperty("email").GetString());
    }

    [Fact]
    public async Task Google_links_existing_customer()
    {
        var email = UniqueEmail("google-existing");
        var existing = await _factory.CreateUserAsync(email, Password);
        Providers.AddGoogle("code-existing", "google-sub-3", email);

        var response = await SignInAsync("google", "code-existing");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(existing.Id.ToString(), body.GetProperty("user").GetProperty("id").GetString());
        Assert.Equal(HttpStatusCode.OK, (await PasswordLoginAsync(email, Password)).StatusCode);
    }

    [Fact]
    public async Task Google_links_unconfirmed_account_and_removes_password()
    {
        // Kẻ xấu đăng ký trước bằng email nạn nhân với mật khẩu của mình, chưa xác nhận.
        var email = UniqueEmail("pre-hijack");
        var existing = await _factory.CreateUserAsync(email, Password);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(existing.Id.ToString()))!;
            user.EmailConfirmed = false;
            Assert.True((await users.UpdateAsync(user)).Succeeded);
        }
        Providers.AddGoogle("code-victim", "google-sub-4", email);

        Assert.Equal(HttpStatusCode.OK, (await SignInAsync("google", "code-victim")).StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(existing.Id.ToString()))!;
            Assert.True(user.EmailConfirmed);
            Assert.False(await users.HasPasswordAsync(user));
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await PasswordLoginAsync(email, Password)).StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.PlatformAdmin)]
    [InlineData(SystemRoles.CheckInStaff)]
    public async Task Google_does_not_link_admin_or_staff(string role)
    {
        var email = UniqueEmail("internal");
        await _factory.CreateUserAsync(email, Password, role: role);
        Providers.AddGoogle("code-internal", "google-sub-5", email);

        await AssertErrorAsync(await SignInAsync("google", "code-internal"), HttpStatusCode.Conflict, "EXTERNAL_ACCOUNT_EXISTS");
        await AssertNoLoginsAsync(email);
    }

    [Fact]
    public async Task Google_does_not_link_account_that_must_change_password()
    {
        var email = UniqueEmail("temp-password");
        var existing = await _factory.CreateUserAsync(email, Password);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(existing.Id.ToString()))!;
            user.MustChangePassword = true;
            Assert.True((await users.UpdateAsync(user)).Succeeded);
        }
        Providers.AddGoogle("code-temp", "google-sub-9", email);

        await AssertErrorAsync(await SignInAsync("google", "code-temp"), HttpStatusCode.Conflict, "EXTERNAL_ACCOUNT_EXISTS");
    }

    [Fact]
    public async Task Google_unverified_email_is_rejected()
    {
        var email = UniqueEmail("unverified");
        Providers.AddGoogle("code-unverified", "google-sub-6", email, emailVerified: false);

        await AssertErrorAsync(await SignInAsync("google", "code-unverified"), HttpStatusCode.BadRequest, "EXTERNAL_EMAIL_MISSING");
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByEmailAsync(email));
    }

    [Fact]
    public async Task Facebook_new_email_creates_account_and_sends_appsecret_proof()
    {
        var email = UniqueEmail("facebook-new");
        Providers.AddFacebook("fb-code", "fb-id-1", email, name: "Trần Thị B");

        var response = await SignInAsync("facebook", "fb-code");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Trần Thị B", body.GetProperty("user").GetProperty("fullName").GetString());
        var me = Providers.Requests.Single(x => x.Uri.AbsolutePath == "/v23.0/me");
        Assert.Contains("appsecret_proof=" + FakeExternalProviderHandler.AppSecretProof("fb-at-fb-code"), me.Uri.Query);
        Assert.Contains("fields=id%2Cname%2Cemail", me.Uri.Query);

        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByEmailAsync(email))!;
        Assert.Equal("Facebook", Assert.Single(await users.GetLoginsAsync(user)).LoginProvider);
    }

    [Fact]
    public async Task Facebook_existing_email_is_409()
    {
        var email = UniqueEmail("facebook-existing");
        await _factory.CreateUserAsync(email, Password);
        Providers.AddFacebook("fb-existing", "fb-id-2", email);

        var response = await SignInAsync("facebook", "fb-existing");

        await AssertErrorAsync(response, HttpStatusCode.Conflict, "EXTERNAL_ACCOUNT_EXISTS");
        await AssertNoLoginsAsync(email);
    }

    [Fact]
    public async Task Facebook_without_email_is_400()
    {
        Providers.AddFacebook("fb-phone", "fb-id-3", email: null);

        await AssertErrorAsync(await SignInAsync("facebook", "fb-phone"), HttpStatusCode.BadRequest, "EXTERNAL_EMAIL_MISSING");
    }

    [Fact]
    public async Task Inactive_linked_account_is_rejected()
    {
        var email = UniqueEmail("inactive");
        Providers.AddGoogle("code-a", "google-sub-7", email);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync("google", "code-a")).StatusCode);
        var user = await FindUserAsync(email);

        await _factory.SetActiveAsync(user.Id, false);
        Providers.AddGoogle("code-b", "google-sub-7", email);
        await AssertErrorAsync(await SignInAsync("google", "code-b"), HttpStatusCode.BadRequest, "EXTERNAL_LOGIN_FAILED");

        await _factory.SetActiveAsync(user.Id, true);
        await _factory.SetLockoutAsync(user.Id);
        Providers.AddGoogle("code-c", "google-sub-7", email);
        await AssertErrorAsync(await SignInAsync("google", "code-c"), HttpStatusCode.BadRequest, "EXTERNAL_LOGIN_FAILED");
    }

    [Fact]
    public async Task Provider_error_returns_login_failed()
    {
        await AssertErrorAsync(await SignInAsync("google", "unknown-code"), HttpStatusCode.BadRequest, "EXTERNAL_LOGIN_FAILED");
        await AssertErrorAsync(await SignInAsync("facebook", "unknown-code"), HttpStatusCode.BadRequest, "EXTERNAL_LOGIN_FAILED");
    }

    [Fact]
    public async Task Missing_code_is_400()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/external/google", new { code = "" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private Task<HttpResponseMessage> SignInAsync(string provider, string code) =>
        _client.PostAsJsonAsync($"/api/auth/external/{provider}", new { code });

    private Task<HttpResponseMessage> PasswordLoginAsync(string email, string password) =>
        _client.PostAsJsonAsync("/api/auth/login", new { email, password });

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, body.GetProperty("error").GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));
    }

    private async Task<ApplicationUser> FindUserAsync(string email)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return (await users.FindByEmailAsync(email))!;
    }

    private async Task AssertNoLoginsAsync(string email)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByEmailAsync(email))!;
        Assert.Empty(await users.GetLoginsAsync(user));
    }

    private static string UniqueEmail(string prefix) =>
        $"{prefix}-{Guid.NewGuid():N}@example.com";
}
