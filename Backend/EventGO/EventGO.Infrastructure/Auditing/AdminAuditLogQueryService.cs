using EventGO.Application.Auditing;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Infrastructure.Auditing;

public sealed class AdminAuditLogQueryService : IAdminAuditLogQueryService
{
    /// <summary>Tên hiển thị của thao tác không có Admin thực hiện.</summary>
    public const string SystemActorName = "Hệ thống";

    private readonly EventGoDbContext _dbContext;

    public AdminAuditLogQueryService(EventGoDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<(List<AdminAuditLogResponse> Items, int TotalCount)> SearchAsync(
        AdminAuditLogQuery query,
        CancellationToken cancellationToken = default)
    {
        var results = BuildQuery(query);

        var totalCount = await results.CountAsync(cancellationToken);
        var items = await results
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    /// <summary>
    /// Lọc và sắp xếp, chưa phân trang. Sắp phụ theo Id để các dòng cùng
    /// thời điểm luôn có thứ tự cố định, phân trang không lặp hay sót dòng.
    /// </summary>
    public IQueryable<AdminAuditLogResponse> BuildQuery(AdminAuditLogQuery query)
    {
        var logs = _dbContext.AdminAuditLogs.AsNoTracking();

        if (query.ActorUserId is { } actorUserId)
        {
            logs = logs.Where(x => x.ActorUserId == actorUserId);
        }

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var action = query.Action.Trim();
            logs = logs.Where(x => x.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(query.TargetType))
        {
            var targetType = query.TargetType.Trim();
            logs = logs.Where(x => x.TargetType == targetType);
        }

        if (!string.IsNullOrWhiteSpace(query.TargetId))
        {
            var targetId = query.TargetId.Trim();
            logs = logs.Where(x => x.TargetId == targetId);
        }

        if (!string.IsNullOrWhiteSpace(query.CorrelationId))
        {
            var correlationId = query.CorrelationId.Trim();
            logs = logs.Where(x => x.CorrelationId == correlationId);
        }

        if (query.From is { } from)
        {
            logs = logs.Where(x => x.CreatedAt >= from);
        }

        if (query.To is { } to)
        {
            logs = logs.Where(x => x.CreatedAt <= to);
        }

        return
            from log in logs
            join user in _dbContext.Users.AsNoTracking()
                on log.ActorUserId equals user.Id into actors
            from user in actors.DefaultIfEmpty()
            orderby log.CreatedAt descending, log.Id descending
            select new AdminAuditLogResponse(
                log.Id,
                log.ActorUserId,
                user == null ? string.Empty : user.Email ?? string.Empty,
                user == null ? SystemActorName : user.FullName,
                log.Action,
                log.TargetType,
                log.TargetId,
                log.BeforeJson,
                log.AfterJson,
                log.Reason,
                log.IpAddress,
                log.CorrelationId,
                log.CreatedAt);
    }
}
