using System.Text.Encodings.Web;
using System.Text.Json;
using EventGO.Application.Auditing;
using EventGO.Domain.Entities;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;

namespace EventGO.Infrastructure.Auditing;

public sealed class AdminAuditLogger : IAdminAuditLogger
{
    // Giữ nguyên chữ tiếng Việt trong JSON để Admin đọc được trực tiếp.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly EventGoDbContext _dbContext;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly TimeProvider _timeProvider;

    public AdminAuditLogger(
        EventGoDbContext dbContext,
        IHttpContextAccessor httpContextAccessor,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _httpContextAccessor = httpContextAccessor;
        _timeProvider = timeProvider;
    }

    public void Add(
        Guid actorUserId,
        string action,
        string targetType,
        string targetId,
        object? before,
        object? after,
        string? reason = null)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        _dbContext.AdminAuditLogs.Add(new AdminAuditLog
        {
            ActorUserId = actorUserId,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            BeforeJson = Serialize(before),
            AfterJson = Serialize(after),
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            IpAddress = httpContext?.Connection.RemoteIpAddress?.ToString(),
            CorrelationId = Truncate(httpContext?.TraceIdentifier, 64),
            CreatedAt = _timeProvider.GetUtcNow()
        });
    }

    private static string? Serialize(object? value) =>
        value is null ? null : JsonSerializer.Serialize(value, JsonOptions);

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
