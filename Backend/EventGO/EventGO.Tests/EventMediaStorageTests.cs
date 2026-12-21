using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EventGO.Application.Authentication;
using EventGO.Application.Events;
using EventGO.Application.Storage;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EventGO.Tests;

public sealed class EventMediaStorageTests : IAsyncLifetime
{
    private const string ValidPassword = "Valid!Pass123";
    private static readonly Guid MusicCategoryId = Guid.Parse("0d6f2a1e-6c1b-4b1e-9a51-1f0a8d6e3b01");

    // Minimal valid 1x1 PNG bytes (signature + IHDR + IDAT + IEND)
    private static readonly byte[] ValidPngBytes =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
        0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
        0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
        0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
        0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
        0x42, 0x60, 0x82
    ];

    // Minimal JPEG header bytes
    private static readonly byte[] ValidJpegBytes =
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46,
        0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01,
        0x00, 0x01, 0x00, 0x00, 0xFF, 0xD9
    ];

    private readonly AuthApiFactory _baseFactory = new();
    private readonly InMemoryObjectStorageService _objectStorage = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = _baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEventApprovalNotifier>();
                services.AddSingleton<IEventApprovalNotifier>(new CapturingEventApprovalNotifier());
                services.RemoveAll<IObjectStorageService>();
                services.AddSingleton<IObjectStorageService>(_objectStorage);
            }));
        _client = _factory.CreateClient();
        await _baseFactory.InitializeDatabaseAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _baseFactory.DisposeAsync();
    }

    [Fact]
    public async Task Upload_cover_and_detail_images_and_create_event_with_images()
    {
        var token = await CreateUserAndLoginAsync("organizer");

        // 1. Upload 1 cover image
        var coverUpload = await UploadSingleAsync(token, "covers", "cover.png", "image/png", ValidPngBytes);
        Assert.Equal(HttpStatusCode.Created, coverUpload.StatusCode);
        var coverJson = await coverUpload.Content.ReadFromJsonAsync<JsonElement>();
        var coverId = coverJson.GetProperty("id").GetGuid();
        var coverUrl = coverJson.GetProperty("url").GetString()!;
        Assert.Equal($"/api/files/{coverId}", coverUrl);

        // 2. Batch upload 2 detail images
        var batchUpload = await UploadBatchAsync(
            token,
            "details",
            [
                ("stage.png", "image/png", ValidPngBytes),
                ("seating-map.jpg", "image/jpeg", ValidJpegBytes)
            ]);
        Assert.Equal(HttpStatusCode.Created, batchUpload.StatusCode);
        var batchJson = await batchUpload.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, batchJson.GetArrayLength());
        var detailId1 = batchJson[0].GetProperty("id").GetGuid();
        var detailId2 = batchJson[1].GetProperty("id").GetGuid();

        // Verify objects stored in MinIO abstraction under expected keys
        Assert.Equal(3, _objectStorage.Objects.Count);
        Assert.Contains(_objectStorage.Objects.Keys, k => k.StartsWith("eventgo-media/events/covers/", StringComparison.Ordinal));
        Assert.Equal(2, _objectStorage.Objects.Keys.Count(k => k.StartsWith("eventgo-media/events/details/", StringComparison.Ordinal)));

        // 3. Create & submit event referencing cover + detail images
        var start = DateTimeOffset.UtcNow.AddDays(10);
        var end = start.AddHours(3);
        var createResponse = await SendJsonAsync(HttpMethod.Post, "/api/events", token, new
        {
            title = "Neon Concert 2026",
            description = "Sự kiện âm nhạc với sơ đồ chỗ ngồi",
            categoryId = MusicCategoryId,
            venueName = "SVĐ Phú Thọ",
            address = "1 Lữ Gia",
            city = "TP. Hồ Chí Minh",
            startsAt = start,
            endsAt = end,
            organizerName = "EventGO Studio",
            coverImageFileId = coverId,
            detailImages = new[]
            {
                new { fileId = detailId1, caption = "Sân khấu chính" },
                new { fileId = detailId2, caption = "Bố trí chỗ ngồi" }
            },
            ticketTypes = new[]
            {
                new
                {
                    name = "Standard",
                    price = 200_000m,
                    totalQuantity = 100,
                    maxQuantityPerOrder = 4,
                    saleStartsAt = DateTimeOffset.UtcNow,
                    saleEndsAt = start
                }
            }
        });

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(coverId, created.GetProperty("coverImageFileId").GetGuid());
        Assert.Equal($"/api/files/{coverId}", created.GetProperty("coverImageUrl").GetString());

        var details = created.GetProperty("detailImages");
        Assert.Equal(2, details.GetArrayLength());
        Assert.Equal(detailId1, details[0].GetProperty("fileId").GetGuid());
        Assert.Equal("Sân khấu chính", details[0].GetProperty("caption").GetString());
        Assert.Equal(0, details[0].GetProperty("displayOrder").GetInt32());
        Assert.Equal(detailId2, details[1].GetProperty("fileId").GetGuid());
        Assert.Equal("Bố trí chỗ ngồi", details[1].GetProperty("caption").GetString());
        Assert.Equal(1, details[1].GetProperty("displayOrder").GetInt32());

        // 4. Anonymous GET /api/files/{id} streams stored image bytes
        var getCover = await _client.GetAsync(coverUrl);
        Assert.Equal(HttpStatusCode.OK, getCover.StatusCode);
        Assert.Equal("image/png", getCover.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ValidPngBytes, await getCover.Content.ReadAsByteArrayAsync());

        var getSeatMap = await _client.GetAsync(details[1].GetProperty("url").GetString());
        Assert.Equal(HttpStatusCode.OK, getSeatMap.StatusCode);
        Assert.Equal("image/jpeg", getSeatMap.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ValidJpegBytes, await getSeatMap.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Upload_validates_auth_file_magic_bytes_and_storage_availability()
    {
        // Unauthenticated upload -> 401
        var unauth = await UploadSingleAsync(null, "covers", "cover.png", "image/png", ValidPngBytes);
        Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

        var token = await CreateUserAndLoginAsync("validator");

        // Fake image (text bytes disguised as .png) -> 400
        var fakeBytes = Encoding.UTF8.GetBytes("not really a png file");
        var fakeUpload = await UploadSingleAsync(token, "covers", "fake.png", "image/png", fakeBytes);
        Assert.Equal(HttpStatusCode.BadRequest, fakeUpload.StatusCode);

        // Disallowed extension (.svg) -> 400
        var svgBytes = Encoding.UTF8.GetBytes("<svg></svg>");
        var svgUpload = await UploadSingleAsync(token, "covers", "xss.svg", "image/svg+xml", svgBytes);
        Assert.Equal(HttpStatusCode.BadRequest, svgUpload.StatusCode);

        // Storage unavailable -> 503
        _objectStorage.SimulateOutage = true;
        var outageUpload = await UploadSingleAsync(token, "covers", "cover.png", "image/png", ValidPngBytes);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, outageUpload.StatusCode);
    }

    [Fact]
    public async Task Event_rejects_other_users_files_and_hides_event_documents_from_public_endpoint()
    {
        var userAToken = await CreateUserAndLoginAsync("usera");
        var userBToken = await CreateUserAndLoginAsync("userb");

        var userAUpload = await UploadSingleAsync(userAToken, "covers", "a.png", "image/png", ValidPngBytes);
        Assert.Equal(HttpStatusCode.Created, userAUpload.StatusCode);
        var userAFileId = (await userAUpload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // User B tries to attach User A's file -> 400
        var start = DateTimeOffset.UtcNow.AddDays(5);
        var hijackResponse = await SendJsonAsync(HttpMethod.Post, "/api/events", userBToken, new
        {
            title = "Hijack Attempt",
            description = "Desc",
            categoryId = MusicCategoryId,
            venueName = "Venue",
            address = "Address",
            city = "HCM",
            startsAt = start,
            endsAt = start.AddHours(2),
            coverImageFileId = userAFileId,
            ticketTypes = new[]
            {
                new
                {
                    name = "GA",
                    price = 100_000m,
                    totalQuantity = 10,
                    maxQuantityPerOrder = 2,
                    saleStartsAt = DateTimeOffset.UtcNow,
                    saleEndsAt = start
                }
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, hijackResponse.StatusCode);

        // Mark an uploaded image as an EventDocument -> GET /api/files/{id} returns 404
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
            var userA = await db.Users.SingleAsync(x => x.Id == db.StoredFiles.Single(f => f.Id == userAFileId).UploadedByUserId);
            var org = new Organization { Name = "Doc Org", ContactEmail = "doc@example.com" };
            var evt = new Event
            {
                OrganizationId = org.Id,
                CategoryId = MusicCategoryId,
                CreatedByUserId = userA.Id,
                Title = "Doc Event",
                Slug = $"doc-event-{Guid.NewGuid():N}",
                Description = "Desc",
                VenueName = "Venue",
                Address = "Addr",
                City = "HCM",
                StartsAt = start,
                EndsAt = start.AddHours(2)
            };
            db.Organizations.Add(org);
            db.Events.Add(evt);
            db.EventDocuments.Add(new EventDocument
            {
                EventId = evt.Id,
                StoredFileId = userAFileId,
                DocumentType = EventDocumentType.EventPermit,
                Description = "Permit scan"
            });
            await db.SaveChangesAsync();
        }

        var docGet = await _client.GetAsync($"/api/files/{userAFileId}");
        Assert.Equal(HttpStatusCode.NotFound, docGet.StatusCode);
    }

    private async Task<HttpResponseMessage> UploadSingleAsync(
        string? token,
        string purpose,
        string fileName,
        string contentType,
        byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(content, "file", fileName);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/files/images?purpose={purpose}")
        {
            Content = form
        };
        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> UploadBatchAsync(
        string token,
        string purpose,
        IEnumerable<(string FileName, string ContentType, byte[] Bytes)> files)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (fileName, contentType, bytes) in files)
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(content, "files", fileName);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/files/images/batch?purpose={purpose}")
        {
            Content = form
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    private async Task<string> CreateUserAndLoginAsync(string prefix)
    {
        var email = $"{prefix}-{Guid.NewGuid():N}@example.com";
        await _baseFactory.CreateUserAsync(email, ValidPassword, role: SystemRoles.Organizer);
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = ValidPassword });
        login.EnsureSuccessStatusCode();
        return (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    private async Task<HttpResponseMessage> SendJsonAsync(
        HttpMethod method,
        string path,
        string token,
        object body)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return await _client.SendAsync(request);
    }

    private sealed class InMemoryObjectStorageService : IObjectStorageService
    {
        public ConcurrentDictionary<string, (byte[] Bytes, string ContentType)> Objects { get; } = new();

        public bool SimulateOutage { get; set; }

        public string ProviderName => "MinIO";

        public string DefaultBucketName => "eventgo-media";

        public async Task UploadAsync(
            string bucketName,
            string objectKey,
            Stream content,
            long sizeBytes,
            string contentType,
            CancellationToken cancellationToken = default)
        {
            if (SimulateOutage)
            {
                throw new HttpRequestException("Simulated MinIO outage");
            }

            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, cancellationToken);
            Objects[$"{bucketName}/{objectKey}"] = (ms.ToArray(), contentType);
        }

        public Task<StoredObjectData?> GetAsync(
            string bucketName,
            string objectKey,
            CancellationToken cancellationToken = default)
        {
            if (Objects.TryGetValue($"{bucketName}/{objectKey}", out var stored))
            {
                return Task.FromResult<StoredObjectData?>(
                    new StoredObjectData(new MemoryStream(stored.Bytes, writable: false), stored.ContentType));
            }

            return Task.FromResult<StoredObjectData?>(null);
        }

        public Task DeleteAsync(
            string bucketName,
            string objectKey,
            CancellationToken cancellationToken = default)
        {
            Objects.TryRemove($"{bucketName}/{objectKey}", out _);
            return Task.CompletedTask;
        }
    }
}
