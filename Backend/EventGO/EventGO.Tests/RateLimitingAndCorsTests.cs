using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EventGO.API.Controllers;
using EventGO.API.Logging;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace EventGO.Tests;

public sealed class RateLimitingAndCorsTests
{
    private const string ExpectedRateLimitMessage =
        "Bạn gửi yêu cầu quá nhanh. Vui lòng thử lại sau ít phút.";

    [Fact]
    public async Task Chat_rate_limit_rejection_returns_vietnamese_json_and_retry_after()
    {
        await using var factory = new AuthApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        // Chưa cấu hình Gemini ApiKey vẫn trả 503 hợp lệ nhưng vẫn bị tính vào quota "chat".
        for (var i = 0; i < 15; i++)
        {
            var response = await client.PostAsJsonAsync(
                "/api/chat",
                new { message = $"Câu hỏi {i + 1}" });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        }

        var rejected = await client.PostAsJsonAsync(
            "/api/chat",
            new { message = "Câu hỏi thứ 16" });

        await AssertRateLimitedResponseAsync(rejected);
    }

    [Fact]
    public async Task Auth_rate_limit_rejection_returns_vietnamese_json_and_retry_after()
    {
        await using var factory = new AuthApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        for (var i = 0; i < 10; i++)
        {
            var response = await client.PostAsJsonAsync(
                "/api/auth/login",
                new { email = "nobody@eventgo.test", password = "Wrong!Pass123" });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var rejected = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = "nobody@eventgo.test", password = "Wrong!Pass123" });

        await AssertRateLimitedResponseAsync(rejected);
    }

    [Fact]
    public async Task Cors_in_development_falls_back_to_localhost_and_exposes_headers()
    {
        await using var baseFactory = new AuthApiFactory();
        await using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Development"));
        using var client = factory.CreateClient();
        await baseFactory.InitializeDatabaseAsync();

        var localhostResponse = await SendWithOriginAsync(client, "http://localhost:5173");
        Assert.Equal(
            "http://localhost:5173",
            Assert.Single(localhostResponse.Headers.GetValues("Access-Control-Allow-Origin")));
        var exposed = string.Join(",", localhostResponse.Headers.GetValues("Access-Control-Expose-Headers"));
        Assert.Contains(EventsController.TotalCountHeader, exposed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(CorrelationIdMiddleware.HeaderName, exposed, StringComparison.OrdinalIgnoreCase);

        var loopbackResponse = await SendWithOriginAsync(client, "http://127.0.0.1:3000");
        Assert.Equal(
            "http://127.0.0.1:3000",
            Assert.Single(loopbackResponse.Headers.GetValues("Access-Control-Allow-Origin")));

        var externalResponse = await SendWithOriginAsync(client, "https://evil.example.com");
        Assert.False(externalResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Cors_in_production_without_allowed_origins_rejects_localhost_and_external()
    {
        await using var baseFactory = new AuthApiFactory();
        await using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Production"));
        using var client = factory.CreateClient();
        await baseFactory.InitializeDatabaseAsync();

        var localhostResponse = await SendWithOriginAsync(client, "http://localhost:5173");
        Assert.False(localhostResponse.Headers.Contains("Access-Control-Allow-Origin"));

        var externalResponse = await SendWithOriginAsync(client, "https://eventgo.vn");
        Assert.False(externalResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Cors_in_production_with_array_config_allows_only_configured_origins()
    {
        await using var baseFactory = new AuthApiFactory();
        await using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Cors:AllowedOrigins:0", "https://eventgo.vn/");
            builder.UseSetting("Cors:AllowedOrigins:1", "https://admin.eventgo.vn");
        });
        using var client = factory.CreateClient();
        await baseFactory.InitializeDatabaseAsync();

        var mainResponse = await SendWithOriginAsync(client, "https://eventgo.vn");
        Assert.Equal(
            "https://eventgo.vn",
            Assert.Single(mainResponse.Headers.GetValues("Access-Control-Allow-Origin")));
        var exposed = string.Join(",", mainResponse.Headers.GetValues("Access-Control-Expose-Headers"));
        Assert.Contains(EventsController.TotalCountHeader, exposed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(CorrelationIdMiddleware.HeaderName, exposed, StringComparison.OrdinalIgnoreCase);

        var adminResponse = await SendWithOriginAsync(client, "https://admin.eventgo.vn");
        Assert.Equal(
            "https://admin.eventgo.vn",
            Assert.Single(adminResponse.Headers.GetValues("Access-Control-Allow-Origin")));

        var localhostResponse = await SendWithOriginAsync(client, "http://localhost:5173");
        Assert.False(localhostResponse.Headers.Contains("Access-Control-Allow-Origin"));

        var otherResponse = await SendWithOriginAsync(client, "https://other.example.com");
        Assert.False(otherResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Cors_in_production_supports_comma_separated_allowed_origins()
    {
        await using var baseFactory = new AuthApiFactory();
        await using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Cors:AllowedOrigins", "https://a.eventgo.vn, https://b.eventgo.vn/");
        });
        using var client = factory.CreateClient();
        await baseFactory.InitializeDatabaseAsync();

        var responseA = await SendWithOriginAsync(client, "https://a.eventgo.vn");
        Assert.Equal(
            "https://a.eventgo.vn",
            Assert.Single(responseA.Headers.GetValues("Access-Control-Allow-Origin")));

        var responseB = await SendWithOriginAsync(client, "https://b.eventgo.vn");
        Assert.Equal(
            "https://b.eventgo.vn",
            Assert.Single(responseB.Headers.GetValues("Access-Control-Allow-Origin")));

        var rejected = await SendWithOriginAsync(client, "https://c.eventgo.vn");
        Assert.False(rejected.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private static async Task<HttpResponseMessage> SendWithOriginAsync(
        HttpClient client,
        string origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.Add("Origin", origin);
        return await client.SendAsync(request);
    }

    private static async Task AssertRateLimitedResponseAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);

        var retryAfter = Assert.Single(response.Headers.GetValues("Retry-After"));
        Assert.True(int.TryParse(retryAfter, out var seconds) && seconds > 0);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(ExpectedRateLimitMessage, json.GetProperty("message").GetString());
    }
}
