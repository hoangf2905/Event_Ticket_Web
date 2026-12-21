using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EventGO.Application.Authentication;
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
