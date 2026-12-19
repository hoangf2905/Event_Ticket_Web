using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EventGO.Tests;

public sealed class SavedEventsApiTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private static readonly Guid MusicCategoryId = Guid.Parse("0d6f2a1e-6c1b-4b1e-9a51-1f0a8d6e3b01");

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
    public async Task Saved_events_endpoints_require_authentication()
    {
        var eventId = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/events/me/saved")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostAsync($"/api/events/{eventId}/save", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.DeleteAsync($"/api/events/{eventId}/save")).StatusCode);
    }

    [Fact]
    public async Task Save_get_and_unsave_flow_is_idempotent_and_isolated_per_user()
    {
        var (ownerToken, ownerId) = await CreateAndLoginUserAsync("owner");
        var (aliceToken, _) = await CreateAndLoginUserAsync("alice");
        var (bobToken, _) = await CreateAndLoginUserAsync("bob");

        var orgId = await SeedOrganizationAsync(ownerId, isActive: true);
        var event1Id = await SeedEventAsync(orgId, ownerId, "Sự kiện thứ nhất", EventStatus.Published);
        var event2Id = await SeedEventAsync(orgId, ownerId, "Sự kiện thứ hai", EventStatus.Published);
        var draftEventId = await SeedEventAsync(orgId, ownerId, "Bản nháp", EventStatus.Draft);

        _ = ownerToken;

        // Không lưu được sự kiện chưa tồn tại hoặc chưa công khai.
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await SendAsync(HttpMethod.Post, $"/api/events/{Guid.NewGuid()}/save", aliceToken)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await SendAsync(HttpMethod.Post, $"/api/events/{draftEventId}/save", aliceToken)).StatusCode);

        // Alice lưu event1 (201), gọi lại vẫn idempotent (200).
        var firstSave = await SendAsync(HttpMethod.Post, $"/api/events/{event1Id}/save", aliceToken);
        Assert.Equal(HttpStatusCode.Created, firstSave.StatusCode);
        using (var doc = JsonDocument.Parse(await firstSave.Content.ReadAsStringAsync()))
        {
            Assert.Equal(event1Id, doc.RootElement.GetProperty("eventId").GetGuid());
            Assert.True(doc.RootElement.GetProperty("saved").GetBoolean());
        }

        var duplicateSave = await SendAsync(HttpMethod.Post, $"/api/events/{event1Id}/save", aliceToken);
        Assert.Equal(HttpStatusCode.OK, duplicateSave.StatusCode);

        // Alice lưu thêm event2 sau đó (phải đứng đầu khi sắp SavedAt giảm dần).
        await Task.Delay(25);
        var secondSave = await SendAsync(HttpMethod.Post, $"/api/events/{event2Id}/save", aliceToken);
        Assert.Equal(HttpStatusCode.Created, secondSave.StatusCode);

        // Kiểm tra unique constraint chỉ tạo đúng 2 dòng trong DB.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            Assert.Equal(2, await db.SavedEvents.CountAsync());
        }

        // Bob chưa lưu sự kiện nào.
        var bobList = await SendAsync(HttpMethod.Get, "/api/events/me/saved", bobToken);
        Assert.Equal(HttpStatusCode.OK, bobList.StatusCode);
        using (var doc = JsonDocument.Parse(await bobList.Content.ReadAsStringAsync()))
        {
            Assert.Equal(0, doc.RootElement.GetArrayLength());
        }

        // Alice thấy đủ 2 sự kiện, mới nhất lên đầu, không lộ trường nội bộ.
        var aliceList = await SendAsync(HttpMethod.Get, "/api/events/me/saved", aliceToken);
        Assert.Equal(HttpStatusCode.OK, aliceList.StatusCode);
        using (var doc = JsonDocument.Parse(await aliceList.Content.ReadAsStringAsync()))
        {
            var items = doc.RootElement;
            Assert.Equal(2, items.GetArrayLength());
            Assert.Equal(event2Id, items[0].GetProperty("id").GetGuid());
            Assert.Equal(event1Id, items[1].GetProperty("id").GetGuid());
            Assert.True(items[0].TryGetProperty("savedAt", out _));
            Assert.False(items[0].TryGetProperty("createdByEmail", out _));
            Assert.False(items[0].TryGetProperty("lastReviewNote", out _));
        }

        // Bob bỏ lưu event1 không ảnh hưởng tới Alice.
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await SendAsync(HttpMethod.Delete, $"/api/events/{event1Id}/save", bobToken)).StatusCode);

        // Alice bỏ lưu event1 (204), gọi lại vẫn idempotent (204).
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await SendAsync(HttpMethod.Delete, $"/api/events/{event1Id}/save", aliceToken)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await SendAsync(HttpMethod.Delete, $"/api/events/{event1Id}/save", aliceToken)).StatusCode);

        var aliceAfterDelete = await SendAsync(HttpMethod.Get, "/api/events/me/saved", aliceToken);
        using (var doc = JsonDocument.Parse(await aliceAfterDelete.Content.ReadAsStringAsync()))
        {
            var items = doc.RootElement;
            Assert.Equal(1, items.GetArrayLength());
            Assert.Equal(event2Id, items[0].GetProperty("id").GetGuid());
        }
    }

    private async Task<(string Token, Guid UserId)> CreateAndLoginUserAsync(
        string prefix)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@eventgo.test";
        var register = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = prefix,
            email,
            password = ValidPassword,
            confirmPassword = ValidPassword
        });
        register.EnsureSuccessStatusCode();

        var login = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            email,
            password = ValidPassword
        });
        login.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var token = doc.RootElement.GetProperty("accessToken").GetString()!;
        var userId = doc.RootElement.GetProperty("user").GetProperty("id").GetGuid();
        return (token, userId);
    }

    private async Task<Guid> SeedOrganizationAsync(Guid ownerId, bool isActive)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();

        var org = new Organization
        {
            Name = $"Org {Guid.NewGuid():N}"[..16],
            IsActive = isActive
        };
        db.Organizations.Add(org);
        db.OrganizationMembers.Add(new OrganizationMember
        {
            OrganizationId = org.Id,
            UserId = ownerId,
            Role = OrganizationMemberRole.Owner,
            IsActive = true
        });
        await db.SaveChangesAsync();
        return org.Id;
    }

    private async Task<Guid> SeedEventAsync(
        Guid orgId,
        Guid createdByUserId,
        string title,
        EventStatus status)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();

        var evt = new Event
        {
            OrganizationId = orgId,
            CategoryId = MusicCategoryId,
            CreatedByUserId = createdByUserId,
            Title = title,
            Slug = $"evt-{Guid.NewGuid():N}",
            Description = "Mô tả sự kiện",
            VenueName = "Nhà hát Lớn",
            Address = "1 Tràng Tiền",
            City = "Hà Nội",
            StartsAt = DateTimeOffset.UtcNow.AddDays(5),
            EndsAt = DateTimeOffset.UtcNow.AddDays(5).AddHours(3),
            Status = status,
            PublishedAt = status == EventStatus.Published ? DateTimeOffset.UtcNow : null,
            RowVersion = [1, 0, 0, 0, 0, 0, 0, 1]
        };
        db.Events.Add(evt);
        await db.SaveChangesAsync();
        return evt.Id;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string token)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }
}
