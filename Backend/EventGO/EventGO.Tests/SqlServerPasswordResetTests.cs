using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// UC03 trên SQL Server thật: hai lần gửi cùng một liên kết đặt lại cùng lúc thì
/// đúng một lần thành công; token, phiên và email thông báo được xử lý trong
/// cùng transaction như trên SQLite.
/// </summary>
public sealed class SqlServerPasswordResetTests
{
    private static string Server()
    {
        var server = Environment.GetEnvironmentVariable("EVENTGO_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server)) Assert.Skip("Set EVENTGO_TEST_SQLSERVER to an isolated SQL Server instance.");
        return server!;
    }

    [Fact]
    public async Task Concurrent_submissions_of_one_reset_link_succeed_exactly_once()
    {
        await using var database = await SqlServerProcedureTestDatabase.CreateAsync(Server());
        await using var context = database.CreateContext();
        var connection = context.Database.GetConnectionString()!;
        await using var factory = new AuthApiFactory(connection);
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var email = $"sql-reset-{Guid.NewGuid():N}@example.com";
        var user = await factory.CreateUserAsync(email, "Valid!Pass123");
        (await client.PostAsJsonAsync("/api/auth/login", new { email, password = "Valid!Pass123" }))
            .EnsureSuccessStatusCode();

        Assert.Equal(
            HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/auth/forgot-password", new { email })).StatusCode);
        Assert.True(factory.EmailSender.TryGetToken(email, out var token));

        var results = await Task.WhenAll(new[] { "First!Valid123", "Second!Valid123" }.Select(password =>
            client.PostAsJsonAsync(
                "/api/auth/reset-password",
                new { token, newPassword = password, confirmPassword = password })));

        Assert.Single(results, x => x.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, x => x.StatusCode == HttpStatusCode.BadRequest);
        Assert.Equal(0, await context.RefreshTokens.CountAsync(x => x.UserId == user.Id && x.RevokedAt == null));
        Assert.Equal(0, await context.PasswordResetTokens.CountAsync(x => x.UserId == user.Id && x.InvalidatedAt == null));
        Assert.Equal(1, await context.EmailOutboxMessages.CountAsync(x => x.Recipients == email));
        Assert.False(context.Database.HasPendingModelChanges());
    }
}
