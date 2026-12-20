using EventGO.Application.Auditing;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventGO.Infrastructure.Auditing;

public sealed class AdminAuditLogQueryService : IAdminAuditLogQueryService
{
    private readonly EventGoDbContext _dbContext;

    public AdminAuditLogQueryService(EventGoDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<(List<AdminAuditLogResponse> Items, int TotalCount)> SearchAsync(
        AdminAuditLogQuery query,
        CancellationToken cancellationToken = default)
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

        if (query.From is { } from)
        {
            logs = logs.Where(x => x.CreatedAt >= from);
        }

        if (query.To is { } to)
        {
            logs = logs.Where(x => x.CreatedAt <= to);
        }

        var totalCount = await logs.CountAsync(cancellationToken);

        var items = await (
            from log in logs
            join user in _dbContext.Users.AsNoTracking()
                on log.ActorUserId equals user.Id
            orderby log.CreatedAt descending
            select new AdminAuditLogResponse(
                log.Id,
                log.ActorUserId,
                user.Email ?? string.Empty,
                user.FullName,
                log.Action,
                log.TargetType,
                log.TargetId,
                log.BeforeJson,
                log.AfterJson,
                log.Reason,
                log.IpAddress,
                log.CreatedAt)
        )
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }
}
