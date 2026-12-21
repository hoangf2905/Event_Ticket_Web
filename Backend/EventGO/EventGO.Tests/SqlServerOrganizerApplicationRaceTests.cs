using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// UC22 ngoại lệ 3: hai Admin xử lý cùng một yêu cầu BTC cùng lúc. Chỉ một quyết
/// định được lưu, người còn lại nhận 409; vai, nhật ký và thông báo khớp người thắng.
/// Chạy trên SQL Server thật vì cần khóa dòng của lệnh UPDATE có điều kiện.
/// </summary>
public sealed class SqlServerOrganizerApplicationRaceTests
{
    private const string Password = "Valid!Pass123";

    private static string Server()
    {
        var server = Environment.GetEnvironmentVariable("EVENTGO_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server)) Assert.Skip("Set EVENTGO_TEST_SQLSERVER to an isolated SQL Server instance.");
        return server!;
    }

    [Fact]
    public async Task Concurrent_approve_and_reject_keep_exactly_one_decision()
    {
        var connection = new SqlConnectionStringBuilder(Server())
        {
            InitialCatalog = $"EventGO_OrganizerRaceTests_{Guid.NewGuid():N}",
            TrustServerCertificate = true
        }.ConnectionString;

        await using var factory = new AuthApiFactory(connection);
        try
        {
            using var client = factory.CreateClient();
            await factory.InitializeDatabaseAsync();
            var firstAdmin = await LoginAsync(factory, client, "admin-a", SystemRoles.PlatformAdmin);
            var secondAdmin = await LoginAsync(factory, client, "admin-b", SystemRoles.PlatformAdmin);

            for (var round = 0; round < 8; round++)
            {
                var applicant = await LoginAsync(factory, client, $"applicant-{round}", SystemRoles.Customer);
                var submit = await SendAsync(client, HttpMethod.Post, "/api/organizer-applications", applicant.Token, new
                {
                    organizationName = $"CLB {round}",
                    contactEmail = "clb@huce.edu.vn",
                    contactPhone = "0912345678",
                    description = "Tổ chức đêm nhạc sinh viên"
                });
                Assert.Equal(HttpStatusCode.Created, submit.StatusCode);
                var applicationId = (await ReadJsonAsync(submit)).GetProperty("id").GetGuid();

                var approveTask = SendAsync(
                    client, HttpMethod.Post, $"/api/admin/organizer-applications/{applicationId}/approve",
                    firstAdmin.Token, new { });
                var rejectTask = SendAsync(
                    client, HttpMethod.Post, $"/api/admin/organizer-applications/{applicationId}/reject",
                    secondAdmin.Token, new { note = "Thiếu thông tin" });
                var responses = await Task.WhenAll(approveTask, rejectTask);

                var winner = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
                var loser = Assert.Single(responses, x => x.StatusCode != HttpStatusCode.OK);
                Assert.Equal(HttpStatusCode.Conflict, loser.StatusCode);
                Assert.Contains(
                    (await ReadJsonAsync(loser)).GetProperty("error").GetProperty("code").GetString(),
                    new[] { "ORGANIZER_APPLICATION_ALREADY_REVIEWED", "CONFLICT" });
                var approved = winner == responses[0];

                await using var scope = factory.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
                var application = await db.OrganizerApplications.AsNoTracking().SingleAsync(x => x.Id == applicationId);
                Assert.Equal(
                    approved ? OrganizerApplicationStatus.Approved : OrganizerApplicationStatus.Rejected,
                    application.Status);
                Assert.Equal(1, await db.AdminAuditLogs.CountAsync(x => x.TargetId == applicationId.ToString()));

                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var user = await users.FindByIdAsync(applicant.UserId.ToString());
                Assert.Equal(
                    [approved ? SystemRoles.Organizer : SystemRoles.Customer],
                    await users.GetRolesAsync(user!));
                Assert.Single(factory.OrganizerApplicationNotifier.Notifications, x => x.Id == applicationId);
            }
        }
        finally
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<EventGoDbContext>().Database.EnsureDeletedAsync();
        }
    }

    private static async Task<(string Token, Guid UserId)> LoginAsync(
        AuthApiFactory factory,
        HttpClient client,
        string prefix,
        string role)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";
        var user = await factory.CreateUserAsync(email, Password, role: role);
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        login.EnsureSuccessStatusCode();
        return ((await ReadJsonAsync(login)).GetProperty("accessToken").GetString()!, user.Id);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string token,
        object body)
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
}
