using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EventGO.Application.Reservations;
using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using EventGO.Infrastructure.Persistence;
using EventGO.Infrastructure.Reservations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EventGO.Tests;

public sealed class ReservationsApiTests : IAsyncLifetime
{
    private readonly ReservationApiTestHost host = new();
    public ValueTask InitializeAsync() => host.InitializeAsync();
    public ValueTask DisposeAsync() => host.DisposeAsync();

    [Fact]
    public async Task Reservation_routes_require_authentication()
    {
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Get, HttpMethod.Delete })
        {
            using var response = await host.SendAsync(method,
                method == HttpMethod.Post ? "/api/reservations" : $"/api/reservations/{Guid.NewGuid()}",
                token: null, body: method == HttpMethod.Post ? host.Request() : null);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        Assert.Equal(0, await host.QueryAsync(db => db.Reservations.CountAsync()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("oversized")]
    public async Task Invalid_idempotency_key_leaves_inventory_and_claims_unchanged(string? key)
    {
        using var response = await host.SendAsync(HttpMethod.Post, "/api/reservations", host.OwnerToken,
            host.Request(), key == "oversized" ? new string('k', 129) : key);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("INVALID_IDEMPOTENCY_KEY", body.GetProperty("error").GetProperty("code").GetString());
        await AssertEmptyInventoryAsync();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Invalid_quantity_leaves_inventory_and_claims_unchanged(int quantity)
    {
        using var response = await host.SendAsync(HttpMethod.Post, "/api/reservations", host.OwnerToken,
            host.Request(quantity), Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertEmptyInventoryAsync();
    }

    [Fact]
    public async Task Same_key_and_payload_returns_same_hold_and_changed_payload_is_conflict()
    {
        const string key = "one-logical-request";
        var first = await host.ReserveAsync(key);
        var repeated = await host.ReserveAsync(key);
        Assert.Equal(first.Id, repeated.Id);
        Assert.Equal(host.Clock.GetUtcNow().Add(ReservationApiTestHost.FixtureDuration), first.ExpiresAt);
        using var conflict = await host.SendAsync(HttpMethod.Post, "/api/reservations", host.OwnerToken,
            host.Request(1), key);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(1, await host.QueryAsync(db => db.Reservations.CountAsync()));
        var inventory = await host.InventoryAsync();
        Assert.Equal(2, inventory.ReservedQuantity);
        Assert.Equal(0, inventory.SoldQuantity);
    }

    [Fact]
    public async Task Foreign_owner_cannot_read_or_cancel_hold()
    {
        var reservation = await host.ReserveAsync();
        var otherToken = await host.CreateUserAsync("other");
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Delete })
        {
            using var response = await host.SendAsync(method, $"/api/reservations/{reservation.Id}", otherToken);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
        Assert.Equal(2, (await host.InventoryAsync()).ReservedQuantity);
        Assert.Equal(ReservationStatus.Active,
            await host.QueryAsync(db => db.Reservations.Select(x => x.Status).SingleAsync()));
    }

    [Fact]
    public async Task Get_at_expiry_releases_once_and_repeated_cancel_does_not_release_again()
    {
        var reservation = await host.ReserveAsync();
        host.Clock.Advance(ReservationApiTestHost.FixtureDuration);
        using var get = await host.SendAsync(HttpMethod.Get, $"/api/reservations/{reservation.Id}", host.OwnerToken);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal(ReservationStatus.Expired,
            (await get.Content.ReadFromJsonAsync<ReservationResponse>())!.Status);
        for (var i = 0; i < 2; i++)
        {
            using var cancel = await host.SendAsync(HttpMethod.Delete, $"/api/reservations/{reservation.Id}", host.OwnerToken);
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }
        var inventory = await host.InventoryAsync();
        Assert.Equal(0, inventory.ReservedQuantity);
        Assert.Equal(0, inventory.SoldQuantity);
        Assert.Equal(1, await host.QueryAsync(db => db.Reservations.CountAsync()));
    }

    private async Task AssertEmptyInventoryAsync()
    {
        Assert.Equal(0, await host.QueryAsync(db => db.Reservations.CountAsync()));
        Assert.Equal(0, await host.QueryAsync(db => db.ReservationItems.CountAsync()));
        var inventory = await host.InventoryAsync();
        Assert.Equal(0, inventory.ReservedQuantity);
        Assert.Equal(0, inventory.SoldQuantity);
    }
}

// Only HTTP contract tests use SQLite operations. SQL atomicity is covered by
// the separate SqlServer suites; no production business service is replaced.
internal sealed class ReservationApiTestHost : IAsyncDisposable
{
    internal static readonly TimeSpan FixtureDuration = TimeSpan.FromMinutes(3);
    private const string Password = "Valid!Pass123";
    private readonly AuthApiFactory basis = new();
    private WebApplicationFactory<Program> factory = null!;
    private HttpClient client = null!;
    public TestTimeProvider Clock { get; } = new(DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
    public string OwnerToken { get; private set; } = "";
    public Guid EventId { get; } = Guid.NewGuid();
    public Guid TicketTypeId { get; } = Guid.NewGuid();

    public async ValueTask InitializeAsync()
    {
        factory = basis.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Reservation:Duration", FixtureDuration.ToString());
            builder.UseSetting("Reservation:SweepInterval", "00:00:00");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(Clock);
                services.RemoveAll<IReservationDatabaseOperations>();
                services.AddScoped<IReservationDatabaseOperations, TestReservationDatabaseOperations>();
            });
        });
        client = factory.CreateClient();
        await basis.InitializeDatabaseAsync();
        var owner = await basis.CreateUserAsync($"buyer-{Guid.NewGuid():N}@example.com", Password);
        OwnerToken = await LoginAsync(owner.Email!);
        await QueryAsync(async db =>
        {
            var org = new Organization { Name = "Reservation API Tests" };
            var category = new EventCategory { Name = "Tests", Slug = $"tests-{Guid.NewGuid():N}" };
            var evt = new Event
            {
                Id = EventId, OrganizationId = org.Id, CategoryId = category.Id,
                CreatedByUserId = owner.Id, Title = "Contract Test", Slug = $"event-{Guid.NewGuid():N}",
                StartsAt = Clock.GetUtcNow().AddDays(1), EndsAt = Clock.GetUtcNow().AddDays(2),
                Status = EventStatus.Published
            };
            db.AddRange(org, category, evt, new TicketType
            {
                Id = TicketTypeId, EventId = EventId, Name = "VIP", Price = 250000m,
                TotalQuantity = 10, MaxQuantityPerOrder = 5,
                SaleStartsAt = Clock.GetUtcNow().AddDays(-1), SaleEndsAt = evt.StartsAt, IsActive = true
            });
            return await db.SaveChangesAsync();
        });
    }

    public object Request(int quantity = 2) => new { eventId = EventId, items = new[] { new { ticketTypeId = TicketTypeId, quantity } } };

    public async Task<ReservationResponse> ReserveAsync(string? key = null)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/reservations", OwnerToken,
            Request(), key ?? Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReservationResponse>())!;
    }

    public async Task<string> CreateUserAsync(string prefix)
    {
        var user = await basis.CreateUserAsync($"{prefix}-{Guid.NewGuid():N}@example.com", Password);
        return await LoginAsync(user.Email!);
    }

    private async Task<string> LoginAsync(string email)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? token, object? body = null, string? key = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (key is not null) request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    public Task<TicketType> InventoryAsync() => QueryAsync(db => db.TicketTypes.AsNoTracking().SingleAsync(x => x.Id == TicketTypeId));

    public async Task<T> QueryAsync<T>(Func<EventGoDbContext, Task<T>> query)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<EventGoDbContext>());
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await factory.DisposeAsync();
        await basis.DisposeAsync();
    }
}
