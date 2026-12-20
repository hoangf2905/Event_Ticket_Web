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

    // NFR14: mỗi request có CorrelationId để truy vết qua log và nhật ký quản trị.
    [Fact]
    public async Task Response_has_correlation_id()
    {
        await using var factory = new AuthApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var response = await client.GetAsync("/api/health");

        var correlationId = Assert.Single(response.Headers.GetValues("X-Correlation-Id"));
        Assert.Equal(32, correlationId.Length);
    }

    [Fact]
    public async Task Valid_incoming_correlation_id_is_echoed()
    {
        await using var factory = new AuthApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.Add("X-Correlation-Id", "abc-123");
        var response = await client.SendAsync(request);

        Assert.Equal("abc-123", Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
    }

    // Lỗi 500 là lúc cần CorrelationId nhất để tra log, nên header phải còn.
    [Fact]
    public async Task Server_error_response_keeps_correlation_id()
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

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/events");
        request.Headers.Add("X-Correlation-Id", "boom-500");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("boom-500", Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
    }

    [Theory]
    [InlineData("abc 123")]
    [InlineData("abc<script>")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")] // 65 ký tự
    public async Task Invalid_correlation_id_is_replaced(string incoming)
    {
        await using var factory = new AuthApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.TryAddWithoutValidation("X-Correlation-Id", incoming);
        var response = await client.SendAsync(request);

        var correlationId = Assert.Single(response.Headers.GetValues("X-Correlation-Id"));
        Assert.NotEqual(incoming, correlationId);
        Assert.Equal(32, correlationId.Length);
    }
}
