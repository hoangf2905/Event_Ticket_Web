using System.Net;
using System.Text.Json;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EventGO.Tests;

public sealed class HealthCheckApiTests
{
    [Fact]
    public async Task Health_endpoint_is_anonymous_and_returns_200_healthy_when_database_is_reachable()
    {
        await using var factory = new AuthApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Equal("EventGO API", root.GetProperty("service").GetString());
        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        Assert.Equal("Healthy", root.GetProperty("checks").GetProperty("database").GetString());
    }

    [Fact]
    public async Task Health_endpoint_returns_503_unhealthy_when_database_is_unreachable()
    {
        await using var baseFactory = new AuthApiFactory();
        await using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<EventGoDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<EventGoDbContext>>();
                services.RemoveAll<EventGoDbContext>();

                var missingDbPath = Path.Combine(
                    Path.GetTempPath(),
                    $"eventgo-missing-{Guid.NewGuid():N}.db");

                services.AddDbContext<EventGoDbContext>(options =>
                    options.UseSqlite($"Data Source={missingDbPath};Mode=ReadOnly"));
            });
        });

        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Equal("EventGO API", root.GetProperty("service").GetString());
        Assert.Equal("Unhealthy", root.GetProperty("status").GetString());
        Assert.Equal("Unhealthy", root.GetProperty("checks").GetProperty("database").GetString());
    }
}
