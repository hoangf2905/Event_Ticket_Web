using EventGO.Application.Authentication;
using EventGO.Application.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

/// <summary>
/// Tra cứu đơn hàng toàn hệ thống (FR61, UC24 bước 1–4). Chỉ PlatformAdmin.
/// </summary>
[ApiController]
[ProducesErrorResponseType(typeof(void))]
[Route("api/admin/orders")]
[Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class PlatformAdminOrdersController : ControllerBase
{
    private readonly IAdminOrderQueryService _queryService;

    public PlatformAdminOrdersController(IAdminOrderQueryService queryService)
    {
        _queryService = queryService;
    }

    /// <summary>
    /// Mới nhất lên đầu. Body là mảng của trang hiện tại;
    /// tổng số kết quả ở header X-Total-Count.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(List<AdminOrderSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Search(
        [FromQuery] AdminOrderQuery query,
        CancellationToken cancellationToken)
    {
        var (items, totalCount) = await _queryService.SearchAsync(query, cancellationToken);
        Response.Headers[EventsController.TotalCountHeader] = totalCount.ToString();
        return Ok(items);
    }

    /// <summary>Chi tiết đơn: khách, sự kiện, thanh toán, vé và lịch sử trạng thái.</summary>
    [HttpGet("{orderId:guid}")]
    [ProducesResponseType(typeof(AdminOrderDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await _queryService.GetAsync(orderId, cancellationToken);
        return order is null ? NotFound() : Ok(order);
    }
}
