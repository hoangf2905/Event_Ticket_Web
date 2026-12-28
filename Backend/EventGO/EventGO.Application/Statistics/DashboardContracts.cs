namespace EventGO.Application.Statistics;

/// <summary>Số liệu tổng quan toàn hệ thống cho Admin Dashboard (đọc trực tiếp từ CSDL).</summary>
public sealed record AdminDashboardStatsResponse(
    decimal TotalTransactionAmount,
    decimal TransactionAmountThisMonth,
    string Currency,
    int PaidOrdersCount,
    int TotalUsers,
    int NewUsersThisMonth,
    int ActiveUsers,
    int PendingEventsCount,
    int PublishedEventsCount,
    int TotalActiveTickets,
    int CheckedInTickets,
    int CheckInCount,
    int CheckInAnomalyCount,
    bool PaymentGateConfigured);

/// <summary>Số liệu tổng quan cho kênh Ban tổ chức (chỉ trong các tổ chức user đang quản lý).</summary>
public sealed record OrganizerDashboardStatsResponse(
    int TotalEventsCount,
    int PublishedEventsCount,
    int SoldTicketsCount,
    int CheckedInTicketsCount,
    int PaidOrdersCount,
    decimal TotalRevenue,
    string Currency);

public interface IDashboardStatisticsService
{
    Task<AdminDashboardStatsResponse> GetAdminDashboardAsync(
        CancellationToken cancellationToken = default);

    Task<OrganizerDashboardStatsResponse> GetOrganizerDashboardAsync(
        Guid currentUserId,
        CancellationToken cancellationToken = default);
}
