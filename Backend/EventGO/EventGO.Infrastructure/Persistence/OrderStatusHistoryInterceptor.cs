using EventGO.Domain.Entities;
using EventGO.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EventGO.Infrastructure.Persistence;

/// <summary>
/// Ghi lịch sử trạng thái đơn (FR61) ngay trước khi lưu: đơn mới thêm dòng
/// (null → trạng thái đầu), đơn đổi Status thêm dòng (cũ → mới). Dòng lịch sử
/// được lưu cùng lần SaveChanges, tức cùng transaction với thay đổi của đơn.
/// Không bắt được ExecuteUpdate hay SQL thô: đổi Orders.Status phải đi qua EF.
/// </summary>
public sealed class OrderStatusHistoryInterceptor : SaveChangesInterceptor
{
    public static readonly OrderStatusHistoryInterceptor Instance = new();

    private OrderStatusHistoryInterceptor()
    {
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        AddHistory(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        AddHistory(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void AddHistory(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();

        // Lần lưu trước hỏng thì dòng lịch sử vẫn ở trạng thái Added; khi lưu
        // lại không thêm lần nữa.
        var pending = context.ChangeTracker.Entries<OrderStatusHistory>()
            .Where(x => x.State == EntityState.Added)
            .Select(x => (x.Entity.OrderId, x.Entity.ToStatus))
            .ToHashSet();

        var changes = new List<OrderStatusHistory>();
        foreach (var entry in context.ChangeTracker.Entries<Order>())
        {
            var order = entry.Entity;
            if (entry.State == EntityState.Added)
            {
                changes.Add(new OrderStatusHistory
                {
                    OrderId = order.Id,
                    FromStatus = null,
                    ToStatus = order.Status,
                    ChangedAt = order.CreatedAt
                });
                continue;
            }

            if (entry.State != EntityState.Modified)
            {
                continue;
            }

            var status = entry.Property(x => x.Status);
            if (!status.IsModified || status.OriginalValue == status.CurrentValue)
            {
                continue;
            }

            changes.Add(new OrderStatusHistory
            {
                OrderId = order.Id,
                FromStatus = status.OriginalValue,
                ToStatus = status.CurrentValue,
                ChangedAt = status.CurrentValue == OrderStatus.Paid && order.PaidAt is { } paidAt
                    ? paidAt
                    : DateTimeOffset.UtcNow
            });
        }

        foreach (var change in changes)
        {
            if (!pending.Contains((change.OrderId, change.ToStatus)))
            {
                context.Set<OrderStatusHistory>().Add(change);
            }
        }
    }
}
