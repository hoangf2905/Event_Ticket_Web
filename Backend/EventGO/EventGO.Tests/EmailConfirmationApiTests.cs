using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// Xác nhận email khi đăng ký (FR07, UC01 luồng 6A). Factory bật xác nhận
/// (cấu hình SMTP giả và ConfirmUrl) và xử lý yêu cầu gửi link ngay trong request.
/// </summary>
public sealed class EmailConfirmationApiTests : IAsyncLifetime
{
    private const string Password = "Valid!Pass123";
    private const string InvalidTokenCode = "CONFIRM_TOKEN_INVALID";

    private readonly AuthApiFactory _factory = new(emailConfirmation: true);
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
    public async Task Register_sends_confirmation_link_and_account_starts_unconfirmed()
    {
        var email = UniqueEmail("register");

        var response = await RegisterAsync(email);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("emailConfirmationRequired").GetBoolean());
        Assert.True(_factory.ConfirmationSender.TryGetToken(email, out var token));
        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);

        var user = await FindUserAsync(email);
        Assert.False(user.EmailConfirmed);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var row = Assert.Single(await db.EmailConfirmationTokens.Where(x => x.UserId == user.Id).ToListAsync());
        Assert.Equal(Sha256Hex(token), row.TokenHash);
        Assert.Equal(TimeSpan.FromHours(24), row.ExpiresAt - row.CreatedAt);
        Assert.Null(row.InvalidatedAt);
    }

    [Fact]
    public async Task Confirm_marks_email_confirmed_once()
    {
        var email = UniqueEmail("confirm");
        var token = await RegisterAndGetTokenAsync(email);

        var first = await ConfirmAsync(token);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True((await FindUserAsync(email)).EmailConfirmed);

        await AssertInvalidTokenAsync(await ConfirmAsync(token));
        await AssertInvalidTokenAsync(await ConfirmAsync("not-a-real-token"));
        await AssertInvalidTokenAsync(await ConfirmAsync(new string('A', 43)));
    }

    [Fact]
    public async Task Expired_link_is_rejected()
    {
        var email = UniqueEmail("expired");
        var token = await RegisterAndGetTokenAsync(email);
        await ShiftBackAsync(email, TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));

        await AssertInvalidTokenAsync(await ConfirmAsync(token));
        Assert.False((await FindUserAsync(email)).EmailConfirmed);
    }

    [Fact]
    public async Task Login_before_confirmation_is_403_only_with_correct_password()
    {
        var email = UniqueEmail("login");
        var token = await RegisterAndGetTokenAsync(email);

        var wrongPassword = await LoginAsync(email, "Wrong!Pass123");
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);

        var unconfirmed = await LoginAsync(email, Password);
        Assert.Equal(HttpStatusCode.Forbidden, unconfirmed.StatusCode);
        var body = await unconfirmed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("EMAIL_NOT_CONFIRMED", body.GetProperty("error").GetProperty("code").GetString());
        Assert.False(body.TryGetProperty("accessToken", out _));

        Assert.Equal(HttpStatusCode.OK, (await ConfirmAsync(token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, Password)).StatusCode);
    }

    [Fact]
    public async Task Resend_is_uniform_respects_cooldown_and_invalidates_old_link()
    {
        var pending = UniqueEmail("pending");
        var first = await RegisterAndGetTokenAsync(pending);
        var confirmed = UniqueEmail("confirmed");
        Assert.Equal(HttpStatusCode.OK, (await ConfirmAsync(await RegisterAndGetTokenAsync(confirmed))).StatusCode);
        _factory.ConfirmationSender.Clear();

        var withinCooldown = await ResendAsync(pending);
        var alreadyConfirmed = await ResendAsync(confirmed);
        var missing = await ResendAsync(UniqueEmail("missing"));

        Assert.Equal(HttpStatusCode.Accepted, withinCooldown.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, alreadyConfirmed.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, missing.StatusCode);
        var body = await withinCooldown.Content.ReadAsStringAsync();
        Assert.Equal(body, await alreadyConfirmed.Content.ReadAsStringAsync());
        Assert.Equal(body, await missing.Content.ReadAsStringAsync());
        Assert.False(_factory.ConfirmationSender.TryGetToken(pending, out _));
        Assert.False(_factory.ConfirmationSender.TryGetToken(confirmed, out _));

        await ShiftBackAsync(pending, TimeSpan.FromSeconds(61));
        Assert.Equal(HttpStatusCode.Accepted, (await ResendAsync(pending)).StatusCode);
        Assert.True(_factory.ConfirmationSender.TryGetToken(pending, out var second));
        Assert.NotEqual(first, second);

        await AssertInvalidTokenAsync(await ConfirmAsync(first));
        Assert.Equal(HttpStatusCode.OK, (await ConfirmAsync(second)).StatusCode);
    }

    [Fact]
    public async Task Reregister_replaces_only_expired_unconfirmed_account()
    {
        var email = UniqueEmail("again");
        await RegisterAndGetTokenAsync(email);
        var original = await FindUserAsync(email);

        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(email)).StatusCode);

        await ShiftBackAsync(email, TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));
        _factory.ConfirmationSender.Clear();
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(email)).StatusCode);
        var replaced = await FindUserAsync(email);
        Assert.NotEqual(original.Id, replaced.Id);
        Assert.True(_factory.ConfirmationSender.TryGetToken(email, out _));

        // Tài khoản đã xác nhận thì không bao giờ bị thay, dù tạo đã lâu.
        var kept = UniqueEmail("kept");
        Assert.Equal(HttpStatusCode.OK, (await ConfirmAsync(await RegisterAndGetTokenAsync(kept))).StatusCode);
        await ShiftBackAsync(kept, TimeSpan.FromDays(3));
        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(kept)).StatusCode);
    }

    [Fact]
    public async Task Reset_password_confirms_email()
    {
        var email = UniqueEmail("reset");
        await RegisterAndGetTokenAsync(email);
        Assert.Equal(
            HttpStatusCode.Accepted,
            (await _client.PostAsJsonAsync("/api/auth/forgot-password", new { email })).StatusCode);
        Assert.True(_factory.EmailSender.TryGetToken(email, out var resetToken));
        const string newPassword = "New!Valid123";

        var reset = await _client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new { token = resetToken, newPassword, confirmPassword = newPassword });

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.True((await FindUserAsync(email)).EmailConfirmed);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, newPassword)).StatusCode);
    }

    [Fact]
    public async Task Admin_created_staff_can_login_without_confirmation()
    {
        var admin = await _factory.CreateUserAsync(UniqueEmail("admin"), Password, role: "PlatformAdmin");
        var adminLogin = await LoginAsync(admin.Email!, Password);
        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);
        var accessToken = (await adminLogin.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("accessToken").GetString();
        var staffEmail = UniqueEmail("staff");
        using var create = new HttpRequestMessage(HttpMethod.Post, "/api/platform-admin/users")
        {
            Content = JsonContent.Create(new
            {
                fullName = "Nhân Viên Soát Vé",
                email = staffEmail,
                phoneNumber = "0912345678",
                role = "CheckInStaff"
            })
        };
        create.Headers.Authorization = new("Bearer", accessToken);

        var created = await _client.SendAsync(create);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var temporaryPassword = (await created.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("temporaryPassword").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(staffEmail, temporaryPassword)).StatusCode);
    }

    [Fact]
    public async Task Without_email_configuration_new_accounts_can_login_immediately()
    {
        await using var factory = new AuthApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var email = UniqueEmail("unconfigured");

        var register = await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Người Đăng Ký",
            email,
            password = Password,
            confirmPassword = Password
        });

        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var body = await register.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("emailConfirmationRequired").GetBoolean());
        Assert.False(factory.ConfirmationSender.TryGetToken(email, out _));
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Turning_confirmation_off_lets_pending_accounts_login()
    {
        await using var factory = new AuthApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var email = UniqueEmail("pending-off");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            // Đăng ký khi còn bật xác nhận, chưa kịp bấm link.
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { Email = email, UserName = email, FullName = "Chờ Xác Nhận" };
            Assert.True((await users.CreateAsync(user, Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, "Customer")).Succeeded);
            Assert.False(user.EmailConfirmed);
        }

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _client.PostAsJsonAsync("/api/auth/login", new { email, password });

    private Task<HttpResponseMessage> ResendAsync(string email) =>
        _client.PostAsJsonAsync("/api/auth/resend-confirmation", new { email });

    private Task<HttpResponseMessage> RegisterAsync(string email) =>
        _client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Người Đăng Ký",
            email,
            password = Password,
            confirmPassword = Password
        });

    private Task<HttpResponseMessage> ConfirmAsync(string token) =>
        _client.PostAsJsonAsync("/api/auth/confirm-email", new { token });

    private async Task<string> RegisterAndGetTokenAsync(string email)
    {
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(email)).StatusCode);
        Assert.True(_factory.ConfirmationSender.TryGetToken(email, out var token));
        return token;
    }

    private async Task<ApplicationUser> FindUserAsync(string email)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(email);
        Assert.NotNull(user);
        return user;
    }

    /// <summary>Lùi thời điểm tạo tài khoản và token của email, thay cho chờ thật.</summary>
    private async Task ShiftBackAsync(string email, TimeSpan by)
    {
        var user = await FindUserAsync(email);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        foreach (var row in await db.EmailConfirmationTokens.Where(x => x.UserId == user.Id).ToListAsync())
        {
            row.CreatedAt -= by;
            row.ExpiresAt -= by;
        }

        var stored = await db.Users.SingleAsync(x => x.Id == user.Id);
        stored.CreatedAt -= by;
        await db.SaveChangesAsync();
    }

    private static async Task AssertInvalidTokenAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(InvalidTokenCode, body.GetProperty("error").GetProperty("code").GetString());
    }

    private static string Sha256Hex(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string UniqueEmail(string prefix) =>
        $"{prefix}-{Guid.NewGuid():N}@example.com";
}
