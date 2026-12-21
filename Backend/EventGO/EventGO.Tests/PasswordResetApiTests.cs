using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EventGO.Infrastructure.Authentication;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// Quên/đặt lại mật khẩu theo OWASP Forgot Password Cheat Sheet và UC03.
/// Factory xử lý yêu cầu ngay (không qua tác vụ nền) để test đọc được token.
/// </summary>
public sealed class PasswordResetApiTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private const string NewPassword = "New!Valid123";
    private const string InvalidTokenCode = "RESET_TOKEN_INVALID";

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
    public async Task Forgot_password_is_uniform_and_only_mails_active_accounts()
    {
        var active = await _factory.CreateUserAsync(UniqueEmail("active"), ValidPassword);
        var inactive = await _factory.CreateUserAsync(UniqueEmail("inactive"), ValidPassword, isActive: false);
        var stampBefore = await GetUserAsync(active.Id);

        var known = await ForgotAsync(active.Email!);
        var unknown = await ForgotAsync(UniqueEmail("missing"));
        var disabled = await ForgotAsync(inactive.Email!);

        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, disabled.StatusCode);
        var body = await known.Content.ReadAsStringAsync();
        Assert.Equal(body, await unknown.Content.ReadAsStringAsync());
        Assert.Equal(body, await disabled.Content.ReadAsStringAsync());

        Assert.True(_factory.EmailSender.TryGetToken(active.Email!, out _));
        Assert.False(_factory.EmailSender.TryGetToken(inactive.Email!, out _));

        // Yêu cầu quên mật khẩu không được thay đổi tài khoản (OWASP).
        var after = await GetUserAsync(active.Id);
        Assert.Equal(stampBefore.SecurityStamp, after.SecurityStamp);
        Assert.Equal(stampBefore.PasswordHash, after.PasswordHash);
        Assert.Null(after.LockoutEnd);
    }

    [Fact]
    public async Task Token_is_random_hashed_and_linked_to_user()
    {
        var user = await _factory.CreateUserAsync(UniqueEmail("hash"), ValidPassword);
        var token = await RequestTokenAsync(user.Email!);

        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var rows = await db.PasswordResetTokens.Where(x => x.UserId == user.Id).ToListAsync();
        var row = Assert.Single(rows);
        Assert.Equal(Sha256Hex(token), row.TokenHash);
        Assert.NotEqual(token, row.TokenHash);
        Assert.Equal(TimeSpan.FromMinutes(15), row.ExpiresAt - row.CreatedAt);
        Assert.Null(row.InvalidatedAt);
    }

    [Fact]
    public async Task Resend_within_cooldown_sends_nothing_and_new_token_invalidates_old()
    {
        var user = await _factory.CreateUserAsync(UniqueEmail("resend"), ValidPassword);
        var first = await RequestTokenAsync(user.Email!);

        _factory.EmailSender.Clear();
        Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync(user.Email!)).StatusCode);
        Assert.False(_factory.EmailSender.TryGetToken(user.Email!, out _));

        await ShiftTokensBackAsync(user.Id, TimeSpan.FromSeconds(61));
        var second = await RequestTokenAsync(user.Email!);
        Assert.NotEqual(first, second);

        var old = await ResetAsync(first, NewPassword);
        await AssertInvalidTokenAsync(old);
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(second, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task At_most_five_tokens_per_hour()
    {
        var user = await _factory.CreateUserAsync(UniqueEmail("hourly"), ValidPassword);
        for (var i = 0; i < 5; i++)
        {
            await RequestTokenAsync(user.Email!);
            await ShiftTokensBackAsync(user.Id, TimeSpan.FromSeconds(61));
        }

        _factory.EmailSender.Clear();
        Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync(user.Email!)).StatusCode);
        Assert.False(_factory.EmailSender.TryGetToken(user.Email!, out _));
    }

    [Fact]
    public async Task Expired_token_is_rejected()
    {
        var user = await _factory.CreateUserAsync(UniqueEmail("expired"), ValidPassword);
        var token = await RequestTokenAsync(user.Email!);
        await ShiftTokensBackAsync(user.Id, TimeSpan.FromMinutes(16));

        await AssertInvalidTokenAsync(await ResetAsync(token, NewPassword));
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(user.Email!, ValidPassword)).StatusCode);
    }

    [Fact]
    public async Task Weak_password_does_not_consume_token()
    {
        var user = await _factory.CreateUserAsync(UniqueEmail("weak"), ValidPassword);
        var token = await RequestTokenAsync(user.Email!);

        var weak = await ResetAsync(token, "weakpassword");
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        var body = await weak.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("errors").GetArrayLength() > 0);

        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(token, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Mismatched_confirmation_is_rejected_without_consuming_token()
    {
        var user = await _factory.CreateUserAsync(UniqueEmail("confirm"), ValidPassword);
        var token = await RequestTokenAsync(user.Email!);

        var mismatch = await _client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new { token, newPassword = NewPassword, confirmPassword = "Other!Valid123" });
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(token, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Reset_revokes_sessions_unlocks_and_is_single_use()
    {
        var user = await _factory.CreateUserAsync(UniqueEmail("sessions"), ValidPassword);
        var login = await (await LoginAsync(user.Email!, ValidPassword))
            .Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = login.GetProperty("accessToken").GetString()!;
        var refreshToken = login.GetProperty("refreshToken").GetString()!;
        var token = await RequestTokenAsync(user.Email!);
        await LockUserAsync(user.Id);

        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(token, NewPassword)).StatusCode);
        await AssertInvalidTokenAsync(await ResetAsync(token, "Other!Valid123"));

        var refresh = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { refreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        using (var me = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me"))
        {
            me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(me)).StatusCode);
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            Assert.All(
                await db.RefreshTokens.Where(x => x.UserId == user.Id).ToListAsync(),
                x => Assert.NotNull(x.RevokedAt));
            var saved = await db.Users.SingleAsync(x => x.Id == user.Id);
            Assert.Null(saved.LockoutEnd);
            Assert.Equal(0, saved.AccessFailedCount);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(user.Email!, ValidPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(user.Email!, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Token_of_deactivated_user_is_rejected()
    {
        var user = await _factory.CreateUserAsync(UniqueEmail("deactivated"), ValidPassword);
        var token = await RequestTokenAsync(user.Email!);
        await _factory.SetActiveAsync(user.Id, false);

        await AssertInvalidTokenAsync(await ResetAsync(token, NewPassword));
    }

    [Fact]
    public async Task Garbage_token_is_rejected_with_the_same_error()
    {
        await AssertInvalidTokenAsync(await ResetAsync("not-a-real-token", NewPassword));
        await AssertInvalidTokenAsync(await ResetAsync(new string('A', 43), NewPassword));
    }

    [Fact]
    public void Full_queue_drops_request_without_error()
    {
        var queue = new ChannelPasswordResetRequestQueue(
            Options.Create(new PasswordResetOptions { QueueCapacity = 1 }),
            NullLogger<ChannelPasswordResetRequestQueue>.Instance);

        Assert.True(queue.TryEnqueue("a@example.com"));
        Assert.False(queue.TryEnqueue("b@example.com"));
    }

    [Fact]
    public async Task Reset_link_contains_only_the_token()
    {
        var transport = new FakeEmailTransport();
        var sender = new SmtpPasswordResetEmailSender(
            Options.Create(new PasswordResetEmailOptions
            {
                ResetUrl = "https://eventgo.test/reset-password"
            }),
            Options.Create(new PasswordResetOptions()),
            transport);
        const string token = "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_AbCdE";

        await sender.SendAsync("user@example.com", token);

        var email = Assert.Single(transport.Sent);
        Assert.Equal(["user@example.com"], email.To);
        Assert.Contains($"https://eventgo.test/reset-password?token={token}", email.Body);
        Assert.DoesNotContain("email=", email.Body);
        Assert.DoesNotContain("user%40example.com", email.Body);
        Assert.Contains("15 phút", email.Body);
    }

    [Fact]
    public async Task Successful_reset_queues_password_changed_notice()
    {
        var user = await _factory.CreateUserAsync(UniqueEmail("notice"), ValidPassword);
        var token = await RequestTokenAsync(user.Email!);

        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(token, NewPassword)).StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var message = await db.EmailOutboxMessages.AsNoTracking()
            .SingleAsync(x => x.Recipients == user.Email);
        Assert.Equal("Mật khẩu EventGO đã được thay đổi", message.Subject);
        Assert.DoesNotContain(NewPassword, message.Body);
        Assert.DoesNotContain(token, message.Body);
        Assert.Contains("Quên mật khẩu", message.Body);
    }

    [Fact]
    public async Task Failed_reset_queues_no_notice()
    {
        var user = await _factory.CreateUserAsync(UniqueEmail("nonotice"), ValidPassword);
        await RequestTokenAsync(user.Email!);

        await AssertInvalidTokenAsync(await ResetAsync(new string('B', 43), NewPassword));

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.False(await db.EmailOutboxMessages.AnyAsync(x => x.Recipients == user.Email));
    }

    [Theory]
    [InlineData("", false, true)]
    [InlineData("https://eventgo.vn/reset-password", false, true)]
    [InlineData("http://eventgo.vn/reset-password", false, false)]
    [InlineData("http://localhost:5173/reset-password", true, true)]
    [InlineData("http://localhost:5173/reset-password", false, false)]
    [InlineData("/reset-password", true, false)]
    [InlineData("ftp://eventgo.vn/reset", true, false)]
    public void Reset_url_must_be_https_outside_development(string url, bool isDevelopment, bool allowed)
    {
        Assert.Equal(allowed, PasswordResetEmailOptions.IsAllowedResetUrl(url, isDevelopment));
    }

    private Task<HttpResponseMessage> ForgotAsync(string email) =>
        _client.PostAsJsonAsync("/api/auth/forgot-password", new { email });

    private Task<HttpResponseMessage> ResetAsync(string token, string password) =>
        _client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new { token, newPassword = password, confirmPassword = password });

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _client.PostAsJsonAsync("/api/auth/login", new { email, password });

    private async Task<string> RequestTokenAsync(string email)
    {
        _factory.EmailSender.Clear();
        Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync(email)).StatusCode);
        Assert.True(_factory.EmailSender.TryGetToken(email, out var token));
        return token;
    }

    private static async Task AssertInvalidTokenAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(InvalidTokenCode, body.GetProperty("error").GetProperty("code").GetString());
    }

    private async Task ShiftTokensBackAsync(Guid userId, TimeSpan by)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        foreach (var row in await db.PasswordResetTokens.Where(x => x.UserId == userId).ToListAsync())
        {
            row.CreatedAt -= by;
            row.ExpiresAt -= by;
        }

        await db.SaveChangesAsync();
    }

    private async Task LockUserAsync(Guid userId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId.ToString());
        Assert.NotNull(user);
        user.AccessFailedCount = 3;
        user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(10);
        Assert.True((await users.UpdateAsync(user)).Succeeded);
    }

    private async Task<ApplicationUser> GetUserAsync(Guid userId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        return await db.Users.AsNoTracking().SingleAsync(x => x.Id == userId);
    }

    private static string Sha256Hex(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string UniqueEmail(string prefix) =>
        $"{prefix}-{Guid.NewGuid():N}@example.com";
}
