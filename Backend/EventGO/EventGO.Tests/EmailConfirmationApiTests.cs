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
