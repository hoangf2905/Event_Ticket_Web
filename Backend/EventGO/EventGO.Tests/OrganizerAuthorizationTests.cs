using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// BR13, UC14 tiền điều kiện: chỉ tài khoản Ban tổ chức (đã được Admin duyệt)
/// mới tạo và quản lý sự kiện. Khách hàng phải gửi yêu cầu làm BTC (FR10).
/// </summary>
public sealed class OrganizerAuthorizationTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private static readonly Guid MusicCategoryId =
        Guid.Parse("0d6f2a1e-6c1b-4b1e-9a51-1f0a8d6e3b01");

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
    public async Task Customer_cannot_create_event_or_personal_organization()
    {
        var (customerToken, _) = await CreateUserAsync("customer");

        var create = await SendAsync(HttpMethod.Post, "/api/events", customerToken, EventBody());

        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal(0, await db.Organizations.CountAsync());
        Assert.Equal(0, await db.Events.CountAsync());
    }

    [Fact]
    public async Task Organizer_can_create_event()
    {
        var (organizerToken, _) = await CreateUserAsync("organizer", SystemRoles.Organizer);

        var create = await SendAsync(HttpMethod.Post, "/api/events", organizerToken, EventBody());

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var mine = await SendAsync(HttpMethod.Get, "/api/events/mine", organizerToken);
        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        Assert.Single((await ReadJsonAsync(mine)).EnumerateArray());
    }

    [Fact]
    public async Task Customer_cannot_manage_events()
    {
        var (organizerToken, _) = await CreateUserAsync("organizer", SystemRoles.Organizer);
        var create = await SendAsync(HttpMethod.Post, "/api/events", organizerToken, EventBody());
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await ReadJsonAsync(create);
        var eventId = created.GetProperty("id").GetGuid();
        var initialStatus = Enum.Parse<EventStatus>(created.GetProperty("status").GetString()!);

        // Khách hàng là Manager của tổ chức (dữ liệu có trước quy trình duyệt BTC)
        // vẫn không được quản lý sự kiện khi chưa có vai Ban tổ chức.
        var (customerToken, customerId) = await CreateUserAsync("customer");
        Guid organizationId;
        Guid ticketTypeId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            organizationId = await db.Events.Where(x => x.Id == eventId).Select(x => x.OrganizationId).SingleAsync();
            ticketTypeId = await db.TicketTypes.Where(x => x.EventId == eventId).Select(x => x.Id).FirstAsync();
            db.OrganizationMembers.Add(new OrganizationMember
            {
                OrganizationId = organizationId,
                UserId = customerId,
                Role = OrganizationMemberRole.Manager
            });
            await db.SaveChangesAsync();
        }

        var ticketTypeBody = new
        {
            name = "Sinh viên",
            price = 100_000m,
            totalQuantity = 50,
            maxQuantityPerOrder = 2,
            saleStartsAt = DateTimeOffset.UtcNow.AddHours(-1),
            saleEndsAt = DateTimeOffset.UtcNow.AddDays(9)
        };
        var requests = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, "/api/events/mine", null),
            (HttpMethod.Put, $"/api/events/{eventId}", EventBody("Đổi tên")),
            (HttpMethod.Post, $"/api/events/{eventId}/submit", new { }),
            (HttpMethod.Post, $"/api/events/{eventId}/publish", new { }),
            (HttpMethod.Post, $"/api/events/{eventId}/pause", new { }),
            (HttpMethod.Post, $"/api/events/{eventId}/resume", new { }),
            (HttpMethod.Post, $"/api/events/{eventId}/cancel", new { reason = "Thử hủy" }),
            (HttpMethod.Delete, $"/api/events/{eventId}", null),
            (HttpMethod.Post, $"/api/events/{eventId}/ticket-types", ticketTypeBody),
            (HttpMethod.Put, $"/api/ticket-types/{ticketTypeId}", ticketTypeBody),
            (HttpMethod.Patch, $"/api/ticket-types/{ticketTypeId}/status", new { isActive = false }),
            (HttpMethod.Get, $"/api/events/{eventId}/staff", null),
            (HttpMethod.Post, $"/api/events/{eventId}/staff", new { email = "staff@example.com" }),
            (HttpMethod.Delete, $"/api/events/{eventId}/staff/{Guid.NewGuid()}", null),
            (HttpMethod.Get, $"/api/organizations/{organizationId}/events", null),
            (HttpMethod.Post, $"/api/organizations/{organizationId}/events", EventBody("Sự kiện khác"))
        };

        foreach (var (method, path, body) in requests)
        {
            var response = await SendAsync(method, path, customerToken, body);
            Assert.True(
                response.StatusCode == HttpStatusCode.Forbidden,
                $"{method} {path} → {(int)response.StatusCode}, mong đợi 403");
        }

        await using var verify = _factory.Services.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var evt = await verifyDb.Events.SingleAsync();
        Assert.Equal(initialStatus, evt.Status);
        Assert.NotEqual("Đổi tên", evt.Title);
        Assert.Equal(2, await verifyDb.TicketTypes.CountAsync(x => x.EventId == eventId && x.IsActive));
    }

    [Fact]
    public async Task Forbidden_responses_explain_why()
    {
        // NFR16: thông báo lỗi dễ hiểu; NFR19: định dạng phản hồi nhất quán.
        var (customerToken, _) = await CreateUserAsync("customer");

        var createEvent = await SendAsync(HttpMethod.Post, "/api/events", customerToken, EventBody());
        Assert.Equal(HttpStatusCode.Forbidden, createEvent.StatusCode);
        var organizerBody = await ReadJsonAsync(createEvent);
        Assert.Equal("ORGANIZER_REQUIRED", organizerBody.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("Ban tổ chức", organizerBody.GetProperty("message").GetString());

        var adminList = await SendAsync(HttpMethod.Get, "/api/admin/organizer-applications", customerToken);
        Assert.Equal(HttpStatusCode.Forbidden, adminList.StatusCode);
        var adminBody = await ReadJsonAsync(adminList);
        Assert.Equal("FORBIDDEN", adminBody.GetProperty("error").GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(adminBody.GetProperty("message").GetString()));
    }

    [Fact]
    public async Task Customer_cannot_change_organization_data_but_can_list_own()
    {
        // BR12: dữ liệu tổ chức là dữ liệu của Ban tổ chức. Khách hàng còn là thành
        // viên (dữ liệu cũ) chỉ xem được danh sách tổ chức của mình.
        var (customerToken, customerId) = await CreateUserAsync("customer");
        var (organizerToken, organizerId) = await CreateUserAsync("organizer", SystemRoles.Organizer);
        var organizationId = await SeedOrganizationAsync(
            (customerId, OrganizationMemberRole.Owner),
            (organizerId, OrganizationMemberRole.Manager));
        Guid organizerMemberId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            organizerMemberId = await db.OrganizationMembers
                .Where(x => x.UserId == organizerId).Select(x => x.Id).SingleAsync();
        }

        var mine = await SendAsync(HttpMethod.Get, "/api/organizations/mine", customerToken);
        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        Assert.Single((await ReadJsonAsync(mine)).EnumerateArray());

        var requests = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, $"/api/organizations/{organizationId}", null),
            (HttpMethod.Put, $"/api/organizations/{organizationId}", OrganizationBody()),
            (HttpMethod.Get, $"/api/organizations/{organizationId}/members", null),
            (HttpMethod.Post, $"/api/organizations/{organizationId}/members", new { email = "x@example.com", role = 2 }),
            (HttpMethod.Put, $"/api/organizations/{organizationId}/members/{organizerMemberId}/role", new { role = 3 }),
            (HttpMethod.Put, $"/api/organizations/{organizationId}/members/{organizerMemberId}/status", new { isActive = false }),
            (HttpMethod.Post, $"/api/organizations/{organizationId}/transfer-ownership", new { newOwnerMemberId = organizerMemberId })
        };

        foreach (var (method, path, body) in requests)
        {
            var response = await SendAsync(method, path, customerToken, body);
            Assert.True(
                response.StatusCode == HttpStatusCode.Forbidden,
                $"{method} {path} → {(int)response.StatusCode}, mong đợi 403");
        }

        await using var verify = _factory.Services.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.Equal("Tổ chức thử", (await verifyDb.Organizations.SingleAsync()).Name);
        var organizerMember = await verifyDb.OrganizationMembers.SingleAsync(x => x.Id == organizerMemberId);
        Assert.Equal(OrganizationMemberRole.Manager, organizerMember.Role);
        Assert.True(organizerMember.IsActive);
    }

    [Fact]
    public async Task Only_organizer_accounts_can_be_manager_or_owner()
    {
        // BR13: vai Ban tổ chức chỉ có được khi Admin duyệt. Manager/Owner quản lý
        // sự kiện như BTC nên phải là tài khoản Ban tổ chức.
        var (ownerToken, ownerId) = await CreateUserAsync("owner", SystemRoles.Organizer);
        var (_, customerId) = await CreateUserAsync("customer");
        var (_, otherOrganizerId) = await CreateUserAsync("organizer", SystemRoles.Organizer);
        var organizationId = await SeedOrganizationAsync(
            (ownerId, OrganizationMemberRole.Owner),
            (customerId, OrganizationMemberRole.Staff));
        string customerEmail, organizerEmail;
        Guid customerMemberId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            customerEmail = await db.Users.Where(x => x.Id == customerId).Select(x => x.Email!).SingleAsync();
            organizerEmail = await db.Users.Where(x => x.Id == otherOrganizerId).Select(x => x.Email!).SingleAsync();
            customerMemberId = await db.OrganizationMembers
                .Where(x => x.UserId == customerId).Select(x => x.Id).SingleAsync();
        }

        var promote = await SendAsync(
            HttpMethod.Put,
            $"/api/organizations/{organizationId}/members/{customerMemberId}/role",
            ownerToken,
            new { role = (int)OrganizationMemberRole.Manager });
        Assert.Equal(HttpStatusCode.BadRequest, promote.StatusCode);
        Assert.Contains("Ban tổ chức", (await ReadJsonAsync(promote)).GetProperty("message").GetString());

        var transfer = await SendAsync(
            HttpMethod.Post,
            $"/api/organizations/{organizationId}/transfer-ownership",
            ownerToken,
            new { newOwnerMemberId = customerMemberId });
        Assert.Equal(HttpStatusCode.BadRequest, transfer.StatusCode);

        // Khách hàng chưa là thành viên: thêm làm Manager bị từ chối.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            db.OrganizationMembers.Remove(await db.OrganizationMembers.SingleAsync(x => x.Id == customerMemberId));
            await db.SaveChangesAsync();
        }

        var addCustomer = await SendAsync(
            HttpMethod.Post,
            $"/api/organizations/{organizationId}/members",
            ownerToken,
            new { email = customerEmail, role = (int)OrganizationMemberRole.Manager });
        Assert.Equal(HttpStatusCode.BadRequest, addCustomer.StatusCode);

        var addOrganizer = await SendAsync(
            HttpMethod.Post,
            $"/api/organizations/{organizationId}/members",
            ownerToken,
            new { email = organizerEmail, role = (int)OrganizationMemberRole.Manager });
        Assert.True(addOrganizer.IsSuccessStatusCode, $"→ {(int)addOrganizer.StatusCode}");

        await using var verify = _factory.Services.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<EventGoDbContext>();
        Assert.False(await verifyDb.OrganizationMembers.AnyAsync(x => x.UserId == customerId));
        Assert.Equal(
            OrganizationMemberRole.Owner,
            (await verifyDb.OrganizationMembers.SingleAsync(x => x.UserId == ownerId)).Role);
    }

    private async Task<Guid> SeedOrganizationAsync(params (Guid UserId, OrganizationMemberRole Role)[] members)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var organization = new Organization
        {
            Name = "Tổ chức thử",
            ContactEmail = $"org-{Guid.NewGuid():N}@example.com"
        };
        db.Organizations.Add(organization);
        foreach (var (userId, role) in members)
        {
            db.OrganizationMembers.Add(new OrganizationMember
            {
                OrganizationId = organization.Id,
                UserId = userId,
                Role = role
            });
        }

        await db.SaveChangesAsync();
        return organization.Id;
    }

    private static object OrganizationBody() => new
    {
        name = "Đổi tên",
        description = "Mô tả",
        contactEmail = "doi@example.com",
        contactPhone = "0912345678",
        address = "Hà Nội"
    };

    private static object EventBody(string title = "Đêm nhạc HUCE")
    {
        var start = DateTimeOffset.UtcNow.AddDays(10);
        return new
        {
            title,
            description = "<p>Mô tả sự kiện</p>",
            categoryId = MusicCategoryId,
            venueName = "Nhà hát Lớn",
            address = "1 Tràng Tiền",
            city = "Hà Nội",
            startsAt = start,
            endsAt = start.AddHours(4),
            ticketTypes = new object[]
            {
                new
                {
                    name = "Thường", price = 200_000m, totalQuantity = 100, maxQuantityPerOrder = 5,
                    saleStartsAt = DateTimeOffset.UtcNow.AddHours(-1), saleEndsAt = start.AddHours(3)
                },
                new
                {
                    name = "VIP", price = 500_000m, totalQuantity = 20, maxQuantityPerOrder = 2,
                    saleStartsAt = DateTimeOffset.UtcNow.AddHours(-1), saleEndsAt = start.AddHours(3)
                }
            }
        };
    }

    private async Task<(string Token, Guid UserId)> CreateUserAsync(
        string prefix,
        string role = SystemRoles.Customer)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";
        var user = await _factory.CreateUserAsync(email, ValidPassword, role: role);
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = ValidPassword });
        login.EnsureSuccessStatusCode();
        return ((await ReadJsonAsync(login)).GetProperty("accessToken").GetString()!, user.Id);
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
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        return await _client.SendAsync(request);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
}
