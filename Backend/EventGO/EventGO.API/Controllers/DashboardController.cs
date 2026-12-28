using EventGO.API.Extensions;
using EventGO.Application.Authentication;
using EventGO.Application.Statistics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

[ApiController]
[ProducesErrorResponseType(typeof(void))]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class DashboardController : ControllerBase
{
    private readonly IDashboardStatisticsService _statistics;

    public DashboardController(IDashboardStatisticsService statistics)
    {
        _statistics = statistics;
    }

    /// <summary>Số liệu tổng quan toàn hệ thống cho Admin Dashboard (dữ liệu thật từ CSDL).</summary>
    [HttpGet("api/admin/dashboard")]
    [HttpGet("api/platform-admin/dashboard")]
    [Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]
    [ProducesResponseType(typeof(AdminDashboardStatsResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAdminDashboard(CancellationToken cancellationToken) =>
        Ok(await _statistics.GetAdminDashboardAsync(cancellationToken));

    /// <summary>Số liệu tổng quan cho kênh Ban tổ chức (giới hạn trong tổ chức đang quản lý).</summary>
    [HttpGet("api/organizer/dashboard")]
    [Authorize(Policy = AuthorizationPolicies.Organizer)]
    [ProducesResponseType(typeof(OrganizerDashboardStatsResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrganizerDashboard(CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        return Ok(await _statistics.GetOrganizerDashboardAsync(userId, cancellationToken));
    }
}
