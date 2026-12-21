using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

var secret =
    builder.Configuration["PAYMENTGATE_SECRET"]
    ?? builder.Configuration["PaymentGate:Secret"]
    ?? "paymentgate_super_secret_42";

var callbackUrl =
    builder.Configuration["MAIN_BACKEND_CALLBACK_URL"]
    ?? builder.Configuration["PaymentGate:MainBackendCallbackUrl"]
    ?? "http://localhost:5248/api/payments/callback";

var bankId =
    builder.Configuration["BANK_ID"]
    ?? builder.Configuration["PaymentGate:BankId"]
    ?? "MB";

var accountName =
    builder.Configuration["BANK_ACCOUNT_NAME"]
    ?? builder.Configuration["PaymentGate:AccountName"]
    ?? "TRINH NGOC HOANG";

var accountNumber =
    builder.Configuration["BANK_ACCOUNT_NUMBER"]
    ?? builder.Configuration["PaymentGate:AccountNumber"]
    ?? "0353910608";

var timestampToleranceSeconds = builder.Configuration.GetValue("PaymentGate:TimestampToleranceSeconds", 300);

builder.Services.AddHttpClient("MainBackend", client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
});

var allowedOrigins = ReadAllowedOrigins(builder.Configuration);

builder.Services.AddCors(options =>
{
    options.AddPolicy("PaymentGateCors", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins);
        }
        else if (builder.Environment.IsDevelopment())
        {
            policy.WithOrigins(
                "http://localhost:5248",
                "http://127.0.0.1:5248",
                "https://localhost:7166",
                "http://localhost:5173",
                "http://127.0.0.1:5173");
        }

        policy
            .AllowAnyMethod()
            .AllowAnyHeader();
    });
});

builder.Services.AddSingleton<ConcurrentDictionary<string, TransactionRecord>>();

var app = builder.Build();
app.UseCors("PaymentGateCors");

app.MapGet("/health", () => Results.Ok(new
{
    service = "EventGO PaymentGate (.NET)",
    status = "ok"
}));

app.MapPost("/api/paymentgate/createbuildpayment", (
    CreatePaymentRequest request,
    HttpContext httpContext,
    ConcurrentDictionary<string, TransactionRecord> transactions,
    ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(request.BookingId) || request.Amount <= 0)
    {
        return Results.BadRequest(new { detail = "booking_id không được trống và amount phải > 0." });
    }

    var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    if (Math.Abs(now - request.Timestamp) > timestampToleranceSeconds)
    {
        return Results.BadRequest(new { detail = "Timestamp hết hạn (quá 5 phút)." });
    }

    var receivedSignature = httpContext.Request.Headers["X-Signature"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(receivedSignature) ||
        !VerifySignature($"{request.BookingId}|{request.Amount}|{request.Timestamp}", receivedSignature, secret))
    {
        logger.LogWarning("Chữ ký không hợp lệ, booking_id={BookingId}", request.BookingId);
        return Results.Json(
            new { detail = "Chữ ký HMAC-SHA256 không hợp lệ." },
            statusCode: StatusCodes.Status401Unauthorized);
    }

    var buildId = $"PG-{Guid.NewGuid():N}"[..15].ToUpperInvariant();
    transactions[buildId] = new TransactionRecord(request.BookingId, request.Amount, now);
    logger.LogInformation("Tạo giao dịch: build_id={BuildId} booking_id={BookingId}", buildId, request.BookingId);

    return Results.Json(
        new CreatePaymentResponse(
            buildId,
            bankId,
            accountName,
            accountNumber,
            "Giao dịch được tạo thành công"),
        statusCode: StatusCodes.Status201Created);
});

app.MapPost("/api/paymentgate/callback", async (
    CallbackTriggerRequest request,
    ConcurrentDictionary<string, TransactionRecord> transactions,
    IHttpClientFactory httpClientFactory,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.BuildId))
    {
        return Results.BadRequest(new { detail = "build_id không được trống." });
    }

    if (!transactions.TryGetValue(request.BuildId, out var tx))
    {
        return Results.NotFound(new { detail = $"build_id '{request.BuildId}' không tồn tại." });
    }

    var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    const string status = "SUCCESS";
    var payload = new WebhookPayload(
        request.BuildId,
        tx.BookingId,
        tx.Amount,
        status,
        timestamp);

    var signatureData = $"{payload.BuildId}|{payload.BookingId}|{payload.Amount}|{payload.Status}|{payload.Timestamp}";
    var signature = ComputeHmacSha256Hex(signatureData, secret);

    var client = httpClientFactory.CreateClient("MainBackend");
    using var webhookRequest = new HttpRequestMessage(HttpMethod.Post, callbackUrl)
    {
        Content = JsonContent.Create(payload)
    };
    webhookRequest.Headers.TryAddWithoutValidation("X-Signature", signature);

    try
    {
        using var response = await client.SendAsync(webhookRequest, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            logger.LogError("Webhook thất bại -> HTTP {StatusCode}: {Body}", (int)response.StatusCode, body);
            return Results.Json(
                new { detail = $"Không thể bắn Webhook (HTTP {(int)response.StatusCode})." },
                statusCode: StatusCodes.Status502BadGateway);
        }

        logger.LogInformation("Webhook gửi thành công -> HTTP {StatusCode}", (int)response.StatusCode);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        logger.LogError(ex, "Webhook thất bại tới {CallbackUrl}", callbackUrl);
        return Results.Json(
            new { detail = $"Không thể bắn Webhook: {ex.Message}" },
            statusCode: StatusCodes.Status502BadGateway);
    }

    return Results.Ok(new
    {
        message = "Đã kích hoạt Webhook thành công",
        build_id = request.BuildId
    });
});

app.Run();

static string ComputeHmacSha256Hex(string data, string secret)
{
    var keyBytes = Encoding.UTF8.GetBytes(secret);
    var dataBytes = Encoding.UTF8.GetBytes(data);
    var hash = HMACSHA256.HashData(keyBytes, dataBytes);
    return Convert.ToHexString(hash).ToLowerInvariant();
}

static bool VerifySignature(string data, string receivedSignature, string secret)
{
    var expected = ComputeHmacSha256Hex(data, secret);
    var expectedBytes = Encoding.UTF8.GetBytes(expected);
    var actualBytes = Encoding.UTF8.GetBytes(receivedSignature.Trim().ToLowerInvariant());

    return expectedBytes.Length == actualBytes.Length
        && CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
}

static string[] ReadAllowedOrigins(IConfiguration configuration)
{
    var sectionValues = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
    var rawValues = sectionValues is { Length: > 0 }
        ? sectionValues
        : [configuration["CORS_ALLOWED_ORIGINS"] ?? configuration["Cors:AllowedOrigins"] ?? string.Empty];

    return rawValues
        .SelectMany(value => value.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .Select(origin => origin.TrimEnd('/'))
        .Where(origin => !string.IsNullOrWhiteSpace(origin))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
}

internal sealed record TransactionRecord(string BookingId, long Amount, long CreatedAt);

internal sealed record CreatePaymentRequest(
    [property: JsonPropertyName("booking_id")] string BookingId,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("timestamp")] long Timestamp);

internal sealed record CreatePaymentResponse(
    [property: JsonPropertyName("build_id")] string BuildId,
    [property: JsonPropertyName("bank_id")] string BankId,
    [property: JsonPropertyName("account_name")] string AccountName,
    [property: JsonPropertyName("account_number")] string AccountNumber,
    [property: JsonPropertyName("message")] string Message);

internal sealed record CallbackTriggerRequest(
    [property: JsonPropertyName("build_id")] string BuildId);

internal sealed record WebhookPayload(
    [property: JsonPropertyName("build_id")] string BuildId,
    [property: JsonPropertyName("booking_id")] string BookingId,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("timestamp")] long Timestamp);

public partial class Program;
