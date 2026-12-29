using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;
using EventGO.API.Authorization;
using EventGO.API.Health;
using EventGO.API.Logging;
using EventGO.Application.Authentication;
using EventGO.Application.Chat;
using EventGO.Infrastructure;
using EventGO.Infrastructure.Authentication;
using EventGO.Infrastructure.Chat;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Serilog;
using Serilog.Events;

var builder = WebApplication.CreateBuilder(args);

// NFR14: log có cấu trúc kèm CorrelationId. Ra console mọi mức từ Information;
// ra file (giữ 14 ngày) từ Warning để lưu lỗi vận hành. Môi trường Testing
// không ghi file.
const string LogTemplate =
    "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {SourceContext}: {Message:lj}{NewLine}{Exception}";
builder.Host.UseSerilog((context, services, logger) =>
{
    logger
        // Mặc định trước, cấu hình (mục "Serilog", vd. biến môi trường
        // Serilog__MinimumLevel__Default=Warning) đọc sau nên ghi đè được.
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
        .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console(outputTemplate: LogTemplate);

    if (!context.HostingEnvironment.IsEnvironment("Testing"))
    {
        logger.WriteTo.File(
            Path.Combine(context.HostingEnvironment.ContentRootPath, "logs", "eventgo-.log"),
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 14,
            restrictedToMinimumLevel: LogEventLevel.Warning,
            outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {CorrelationId} {SourceContext}: {Message:lj}{NewLine}{Exception}");
    }
});

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy =
            JsonNamingPolicy.CamelCase;
    });
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.OperationFilter<EventGO.API.Swagger.ValidationProblemResponseOperationFilter>();

    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "EventGO API",
        Version = "v1"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Dán accessToken nhận được sau khi đăng nhập."
    });

    options.AddSecurityRequirement(document =>
        new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(
                "Bearer", document)] = []
        });
});

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpClient<IChatService, GeminiChatService>((sp, client) =>
{
    var geminiOptions = sp.GetRequiredService<IOptions<GeminiOptions>>().Value;
    var timeoutSeconds = geminiOptions.TimeoutSeconds > 0
        ? geminiOptions.TimeoutSeconds
        : 15;
    client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
});
// Đổi code đăng nhập Google/Facebook (ExternalLoginService).
builder.Services.AddHttpClient<ExternalIdentityClient>(client =>
    client.Timeout = TimeSpan.FromSeconds(15));
// Lỗi chưa bắt trả 500 dạng ProblemDetails (UseExceptionHandler bên dưới).
builder.Services.AddProblemDetails();

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database");
builder.Services.AddAuthorization(options =>
{
    // Mặc định mọi endpoint yêu cầu đăng nhập, kể cả controller mới
    // quên gắn [Authorize]. Endpoint công khai phải gắn [AllowAnonymous].
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    options.AddPolicy(
        AuthorizationPolicies.PlatformAdmin,
        policy => policy.RequireRole(SystemRoles.PlatformAdmin));
    options.AddPolicy(
        AuthorizationPolicies.Organizer,
        policy => policy.RequireRole(SystemRoles.Organizer));
    options.AddPolicy(
        AuthorizationPolicies.CheckInStaff,
        policy => policy.RequireRole(SystemRoles.CheckInStaff));
    options.AddPolicy(
        AuthorizationPolicies.EventStaffManager,
        policy => policy.RequireRole(SystemRoles.Organizer, SystemRoles.PlatformAdmin));
});
// NFR16: 403 do policy có body giải thích lý do.
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, ForbiddenResponseHandler>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode =
        StatusCodes.Status429TooManyRequests;

    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode =
            StatusCodes.Status429TooManyRequests;

        var retryAfterSeconds = context.Lease.TryGetMetadata(
            MetadataName.RetryAfter,
            out var retryAfter)
            ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
            : 60;
        context.HttpContext.Response.Headers.RetryAfter =
            retryAfterSeconds.ToString(CultureInfo.InvariantCulture);

        await context.HttpContext.Response.WriteAsJsonAsync(
            new { message = "Bạn gửi yêu cầu quá nhanh. Vui lòng thử lại sau ít phút." },
            cancellationToken);
    };

    options.AddPolicy("auth", context =>
    {
        var clientIp = context.Connection.RemoteIpAddress?
            .ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"{clientIp}:{context.Request.Path}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    options.AddPolicy("chat", context =>
    {
        var userId = context.User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var partitionKey = !string.IsNullOrWhiteSpace(userId)
            ? $"user:{userId}"
            : $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: partitionKey,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 15,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
});

var allowedOrigins = ReadAllowedOrigins(builder.Configuration);

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins);
        }
        else if (builder.Environment.IsDevelopment())
        {
            policy.SetIsOriginAllowed(origin =>
                Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                && (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                    || uri.Host.Equals("127.0.0.1", StringComparison.Ordinal)));
        }

        policy
            .AllowAnyHeader()
            .AllowAnyMethod()
            // Tổng số kết quả của GET /api/events (body vẫn là mảng thuần).
            .WithExposedHeaders(
                EventGO.API.Controllers.EventsController.TotalCountHeader,
                // Để giao diện hiện mã tra cứu khi báo lỗi.
                CorrelationIdMiddleware.HeaderName);
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api/payments/callback")
        && !context.Request.Path.StartsWithSegments("/api/payments/webhooks"),
    branch => branch.UseHttpsRedirection());

app.UseRouting();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseSerilogRequestLogging();
// Đặt sau CorrelationId để log lỗi 500 mang CorrelationId và response vẫn có header.
// Development: trang lỗi chi tiết cho lập trình viên; môi trường khác: ProblemDetails.
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler();
}

app.UseCors("Frontend");

app.UseRateLimiter();

app.UseAuthentication();
// UC01 luồng 6C: chặn API khi tài khoản chưa đổi mật khẩu tạm.
app.UseMiddleware<PasswordChangeRequiredMiddleware>();
app.UseAuthorization();

app.MapControllers();

app.MapHealthChecks("/api/health", new HealthCheckOptions
{
    ResponseWriter = WriteHealthResponseAsync
}).AllowAnonymous();

app.Run();

static Task WriteHealthResponseAsync(HttpContext context, HealthReport report)
{
    var payload = new
    {
        service = "EventGO API",
        status = report.Status.ToString(),
        checks = report.Entries.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.Status.ToString())
    };

    return context.Response.WriteAsJsonAsync(payload, context.RequestAborted);
}

static string[] ReadAllowedOrigins(IConfiguration configuration)
{
    var sectionValues = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
    var rawValues = sectionValues is { Length: > 0 }
        ? sectionValues
        : [configuration["Cors:AllowedOrigins"] ?? string.Empty];

    return rawValues
        .SelectMany(value => value.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .Select(origin => origin.TrimEnd('/'))
        .Where(origin => !string.IsNullOrWhiteSpace(origin))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
}

public partial class Program;
