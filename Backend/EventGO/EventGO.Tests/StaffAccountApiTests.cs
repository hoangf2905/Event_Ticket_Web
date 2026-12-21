using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EventGO.Application.Auditing;
using EventGO.Application.Authentication;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// FR65, UC22 luồng 4D: Admin tạo tài khoản Nhân viên check-in hoặc Admin bằng mật khẩu tạm.
/// UC01 luồng 6C: người dùng phải đổi mật khẩu tạm trước khi dùng hệ thống.
/// </summary>
public sealed class StaffAccountApiTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private const string NewPassword = "Doi!MatKhau456";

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
    public async Task Admin_creates_staff_and_temp_password_works()
    {
        var admin = await LoginNewUserAsync("admin", SystemRoles.PlatformAdmin);
        var email = UniqueEmail("staff");

        var create = await SendAsync(
            HttpMethod.Post, "/api/platform-admin/users", admin, StaffBody(email));

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var body = await ReadJsonAsync(create);
        var temporaryPassword = body.GetProperty("temporaryPassword").GetString()!;
        AssertStrongTemporaryPassword(temporaryPassword);
        var user = body.GetProperty("user");
        Assert.Equal(email, user.GetProperty("email").GetString());
        Assert.Equal("Nguyễn Văn Soát", user.GetProperty("fullName").GetString());
        Assert.Equal("0912345678", user.GetProperty("phoneNumber").GetString());
        Assert.True(user.GetProperty("isActive").GetBoolean());
        Assert.True(user.GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(
            [SystemRoles.CheckInStaff],
            user.GetProperty("systemRoles").EnumerateArray().Select(x => x.GetString()!).ToArray());

        var login = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = temporaryPassword });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loggedIn = (await ReadJsonAsync(login)).GetProperty("user");
        Assert.True(loggedIn.GetProperty("mustChangePassword").GetBoolean());
        Assert.Contains(
            SystemRoles.CheckInStaff,
            loggedIn.GetProperty("systemRoles").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task Admin_can_create_another_admin_with_temp_password()
    {
        var admin = await LoginNewUserAsync("admin", SystemRoles.PlatformAdmin);

        var create = await SendAsync(
            HttpMethod.Post,
            "/api/platform-admin/users",
            admin,
            StaffBody(UniqueEmail("admin2"), SystemRoles.PlatformAdmin));

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var user = (await ReadJsonAsync(create)).GetProperty("user");
        Assert.Equal(
            [SystemRoles.PlatformAdmin],
            user.GetProperty("systemRoles").EnumerateArray().Select(x => x.GetString()!).ToArray());
    }

    [Fact]
    public async Task Must_change_password_blocks_other_apis()
    {
        var (token, _) = await CreateStaffAndLoginAsync();

        var tickets = await SendAsync(HttpMethod.Get, "/api/tickets/mine", token);
        Assert.Equal(HttpStatusCode.Forbidden, tickets.StatusCode);
        var error = await ReadJsonAsync(tickets);
        Assert.Equal(
            "PASSWORD_CHANGE_REQUIRED",
            error.GetProperty("error").GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));

        var me = await SendAsync(HttpMethod.Get, "/api/auth/me", token);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.True((await ReadJsonAsync(me)).GetProperty("mustChangePassword").GetBoolean());

        // Trang công khai gọi được cả khi không có token, chặn cũng không bảo vệ thêm gì.
        var publicEvents = await SendAsync(HttpMethod.Get, "/api/events", token);
        Assert.Equal(HttpStatusCode.OK, publicEvents.StatusCode);
    }

    [Fact]
    public async Task Refresh_does_not_bypass_password_change()
    {
        var (_, login) = await CreateStaffAndLoginAsync();
        var refreshToken = login.GetProperty("refreshToken").GetString()!;

        var refresh = await _client.PostAsJsonAsync(
            "/api/auth/refresh-token",
            new { refreshToken });

        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var refreshed = await ReadJsonAsync(refresh);
        Assert.True(refreshed.GetProperty("user").GetProperty("mustChangePassword").GetBoolean());
        var newToken = refreshed.GetProperty("accessToken").GetString()!;

        var tickets = await SendAsync(HttpMethod.Get, "/api/tickets/mine", newToken);
        Assert.Equal(HttpStatusCode.Forbidden, tickets.StatusCode);
        Assert.Equal(
            "PASSWORD_CHANGE_REQUIRED",
            (await ReadJsonAsync(tickets)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task After_change_password_access_is_normal()
    {
        var (token, login) = await CreateStaffAndLoginAsync();
        var email = login.GetProperty("user").GetProperty("email").GetString()!;
        var temporaryPassword = login.GetProperty("temporaryPasswordForTest").GetString()!;

        var change = await SendAsync(
            HttpMethod.Post,
            "/api/auth/change-password",
            token,
            new
            {
                currentPassword = temporaryPassword,
                newPassword = NewPassword,
                confirmPassword = NewPassword
            });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        var relogin = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = NewPassword });
        Assert.Equal(HttpStatusCode.OK, relogin.StatusCode);
        var body = await ReadJsonAsync(relogin);
        Assert.False(body.GetProperty("user").GetProperty("mustChangePassword").GetBoolean());

        var tickets = await SendAsync(
            HttpMethod.Get,
            "/api/tickets/mine",
            body.GetProperty("accessToken").GetString()!);
        Assert.Equal(HttpStatusCode.OK, tickets.StatusCode);
    }

    [Fact]
    public async Task Reset_password_by_email_also_clears_the_flag()
    {
        var (_, login) = await CreateStaffAndLoginAsync();
        var email = login.GetProperty("user").GetProperty("email").GetString()!;

        var forgot = await _client.PostAsJsonAsync("/api/auth/forgot-password", new { email });
        Assert.True(forgot.IsSuccessStatusCode);
        Assert.True(_factory.EmailSender.TryGetToken(email, out var resetToken));
        var reset = await _client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new
            {
                email,
                token = resetToken,
                newPassword = NewPassword,
                confirmPassword = NewPassword
            });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        var relogin = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = NewPassword });
        var body = await ReadJsonAsync(relogin);
        Assert.False(body.GetProperty("user").GetProperty("mustChangePassword").GetBoolean());
    }

    [Theory]
    [InlineData(SystemRoles.Customer)]
    [InlineData(SystemRoles.Organizer)]
    [InlineData("Nobody")]
    public async Task Create_with_other_role_returns_400(string role)
    {
        var admin = await LoginNewUserAsync("admin", SystemRoles.PlatformAdmin);

        var create = await SendAsync(
            HttpMethod.Post,
            "/api/platform-admin/users",
            admin,
            StaffBody(UniqueEmail("staff"), role));

        Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
        Assert.Equal(
            "INVALID_ROLE",
            (await ReadJsonAsync(create)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Duplicate_email_returns_409()
    {
        var admin = await LoginNewUserAsync("admin", SystemRoles.PlatformAdmin);
        var email = UniqueEmail("staff");
        var first = await SendAsync(
            HttpMethod.Post, "/api/platform-admin/users", admin, StaffBody(email));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await SendAsync(
            HttpMethod.Post,
            "/api/platform-admin/users",
            admin,
            StaffBody(email.ToUpperInvariant()));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(
            "EMAIL_EXISTS",
            (await ReadJsonAsync(second)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Invalid_phone_returns_400()
    {
        var admin = await LoginNewUserAsync("admin", SystemRoles.PlatformAdmin);
        var body = new
        {
            fullName = "Nguyễn Văn Soát",
            email = UniqueEmail("staff"),
            phoneNumber = "12345",
            role = SystemRoles.CheckInStaff
        };

        var create = await SendAsync(HttpMethod.Post, "/api/platform-admin/users", admin, body);

        Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.Customer)]
    [InlineData(SystemRoles.Organizer)]
    public async Task Non_admin_cannot_create_staff(string role)
    {
        var token = await LoginNewUserAsync("user", role);

        var create = await SendAsync(
            HttpMethod.Post,
            "/api/platform-admin/users",
            token,
            StaffBody(UniqueEmail("staff")));

        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task Audit_does_not_contain_password()
    {
        var admin = await LoginNewUserAsync("admin", SystemRoles.PlatformAdmin);
        var email = UniqueEmail("staff");
        var create = await SendAsync(
            HttpMethod.Post, "/api/platform-admin/users", admin, StaffBody(email));
        var body = await ReadJsonAsync(create);
        var temporaryPassword = body.GetProperty("temporaryPassword").GetString()!;
        var userId = body.GetProperty("user").GetProperty("id").GetGuid();

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var log = await db.AdminAuditLogs.SingleAsync(x => x.Action == AdminAuditActions.UserCreate);
        Assert.Equal(AdminAuditTargets.User, log.TargetType);
        Assert.Equal(userId.ToString(), log.TargetId);
        Assert.NotNull(log.AfterJson);
        Assert.Contains(email, log.AfterJson);
        Assert.Contains(SystemRoles.CheckInStaff, log.AfterJson);
        Assert.DoesNotContain(temporaryPassword, log.AfterJson);
        Assert.DoesNotContain(temporaryPassword, log.BeforeJson ?? string.Empty);
    }

    [Fact]
    public async Task Staff_cannot_submit_organizer_application()
    {
        var (token, _) = await CreateStaffAndLoginAsync();
        token = await ChangePasswordAndLoginAsync(token);

        var submit = await SendAsync(
            HttpMethod.Post,
            "/api/organizer-applications",
            token,
            new
            {
                organizationName = "CLB Soát vé",
                contactEmail = "clb@huce.edu.vn",
                contactPhone = "0912345678",
                description = "Mô tả"
            });

        Assert.Equal(HttpStatusCode.Conflict, submit.StatusCode);
        Assert.Equal(
            "ALREADY_ORGANIZER",
            (await ReadJsonAsync(submit)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Approve_when_applicant_became_staff_returns_409_and_keeps_role()
    {
        var admin = await LoginNewUserAsync("admin", SystemRoles.PlatformAdmin);
        var email = UniqueEmail("applicant");
        var applicant = await _factory.CreateUserAsync(email, ValidPassword);
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = ValidPassword });
        var customerToken = (await ReadJsonAsync(login)).GetProperty("accessToken").GetString()!;
        var submit = await SendAsync(
            HttpMethod.Post,
            "/api/organizer-applications",
            customerToken,
            new
            {
                organizationName = "CLB",
                contactEmail = "clb@huce.edu.vn",
                contactPhone = "0912345678",
                description = "Mô tả"
            });
        Assert.Equal(HttpStatusCode.Created, submit.StatusCode);
        var applicationId = (await ReadJsonAsync(submit)).GetProperty("id").GetGuid();
        var assign = await SendAsync(
            HttpMethod.Put,
            $"/api/platform-admin/users/{applicant.Id}/system-role",
            admin,
            new { role = SystemRoles.CheckInStaff });
        Assert.Equal(HttpStatusCode.OK, assign.StatusCode);

        var approve = await SendAsync(
            HttpMethod.Post,
            $"/api/admin/organizer-applications/{applicationId}/approve",
            admin,
            new { note = (string?)null });

        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);
        Assert.Equal(
            "ALREADY_ORGANIZER",
            (await ReadJsonAsync(approve)).GetProperty("error").GetProperty("code").GetString());
        var found = await SendAsync(
            HttpMethod.Get,
            $"/api/platform-admin/users?email={Uri.EscapeDataString(email)}",
            admin);
        Assert.Equal(
            [SystemRoles.CheckInStaff],
            (await ReadJsonAsync(found)).GetProperty("systemRoles").EnumerateArray()
                .Select(x => x.GetString()!).ToArray());
    }

    private static void AssertStrongTemporaryPassword(string password)
    {
        Assert.Equal(12, password.Length);
        Assert.Contains(password, char.IsUpper);
        Assert.Contains(password, char.IsLower);
        Assert.Contains(password, char.IsDigit);
        Assert.Contains(password, c => !char.IsLetterOrDigit(c));
    }

    /// <summary>Admin tạo nhân viên, nhân viên đăng nhập bằng mật khẩu tạm.</summary>
    private async Task<(string Token, JsonElement Login)> CreateStaffAndLoginAsync()
    {
        var admin = await LoginNewUserAsync("admin", SystemRoles.PlatformAdmin);
        var email = UniqueEmail("staff");
        var create = await SendAsync(
            HttpMethod.Post, "/api/platform-admin/users", admin, StaffBody(email));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var temporaryPassword = (await ReadJsonAsync(create))
            .GetProperty("temporaryPassword").GetString()!;

        var login = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = temporaryPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await ReadJsonAsync(login);

        // Gắn mật khẩu tạm vào kết quả để test đổi mật khẩu dùng lại.
        var withPassword = JsonSerializer.SerializeToElement(new
        {
            accessToken = body.GetProperty("accessToken").GetString(),
            refreshToken = body.GetProperty("refreshToken").GetString(),
            user = body.GetProperty("user"),
            temporaryPasswordForTest = temporaryPassword
        });
        return (body.GetProperty("accessToken").GetString()!, withPassword);
    }

    private async Task<string> ChangePasswordAndLoginAsync(string token)
    {
        var me = await ReadJsonAsync(await SendAsync(HttpMethod.Get, "/api/auth/me", token));
        var email = me.GetProperty("email").GetString()!;
        // Lấy lại mật khẩu tạm không được, nên đặt lại bằng email cho gọn.
        var forgot = await _client.PostAsJsonAsync("/api/auth/forgot-password", new { email });
        Assert.True(forgot.IsSuccessStatusCode);
        Assert.True(_factory.EmailSender.TryGetToken(email, out var resetToken));
        var reset = await _client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new { email, token = resetToken, newPassword = NewPassword, confirmPassword = NewPassword });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        var login = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = NewPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return (await ReadJsonAsync(login)).GetProperty("accessToken").GetString()!;
    }

    private static object StaffBody(string email, string role = SystemRoles.CheckInStaff) => new
    {
        fullName = "Nguyễn Văn Soát",
        email,
        phoneNumber = "0912345678",
        role
    };

    private static string UniqueEmail(string prefix) => $"{prefix}-{Guid.NewGuid():N}@example.com";

    private async Task<string> LoginNewUserAsync(string prefix, string role)
    {
        var email = UniqueEmail(prefix);
        await _factory.CreateUserAsync(email, ValidPassword, role: role);
        var login = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = ValidPassword });
        login.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(login)).GetProperty("accessToken").GetString()!;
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
