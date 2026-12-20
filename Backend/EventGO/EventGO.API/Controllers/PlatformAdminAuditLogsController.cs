using EventGO.Application.Auditing;
using EventGO.Application.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

/// <summary>
/// Lịch sử thao tác quản trị (FR70, UC27-3A): ai làm gì, khi nào,
/// giá trị trước/sau. Chỉ PlatformAdmin.
/// </summary>
[ApiController]
[ProducesErrorResponseType(typeof(void))]
[Route("api/admin/audit-logs")]
[Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class PlatformAdminAuditLogsController : ControllerBase
{
    private readonly IAdminAuditLogQueryService _queryService;

    public PlatformAdminAuditLogsController(IAdminAuditLogQueryService queryService)
    {
        _queryService = queryService;
    }

    /// <summary>
    /// Mới nhất lên đầu. Body là mảng của trang hiện tại;
    /// tổng số kết quả ở header X-Total-Count.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(List<AdminAuditLogResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Search(
        [FromQuery] AdminAuditLogQuery query,
        CancellationToken cancellationToken)
    {
        var (items, totalCount) = await _queryService.SearchAsync(query, cancellationToken);
        Response.Headers[EventsController.TotalCountHeader] = totalCount.ToString();
        return Ok(items);
    }
}
