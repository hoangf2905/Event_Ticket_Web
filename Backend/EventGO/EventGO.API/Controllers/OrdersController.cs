using EventGO.API.Extensions;
using EventGO.Application.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

[ApiController]
[Authorize]
[Route("api/orders")]
public sealed class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;

    public OrdersController(IOrderService orderService)
    {
        _orderService = orderService;
    }

    [HttpGet("mine")]
    [ProducesResponseType(typeof(List<OrderSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        return Ok(await _orderService.GetMineAsync(userId, cancellationToken));
    }

    [HttpGet("{orderId:guid}")]
    [ProducesResponseType(typeof(OrderSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var order = await _orderService.GetByIdAsync(userId, orderId, cancellationToken);
        return order is null
            ? NotFound(new { error = new { code = "ORDER_NOT_FOUND" }, message = "Không tìm thấy đơn hàng." })
            : Ok(order);
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = await _orderService.CreateAsync(
            userId, request, cancellationToken);

        if (result.Error == OrderError.None)
        {
            return StatusCode(StatusCodes.Status201Created, result.Order);
        }

        var code = result.Error.ToString().ToUpperInvariant();
        return result.Error switch
        {
            OrderError.ReservationNotFound => NotFound(new { error = new { code } }),
            OrderError.ReservationExpired => Conflict(new { error = new { code = "RESERVATION_EXPIRED" } }),
            OrderError.ReservationNotActive or OrderError.AlreadyCreated
                or OrderError.ConcurrencyConflict => Conflict(new { error = new { code } }),
            OrderError.CurrencyMismatch => UnprocessableEntity(new { error = new { code } }),
            OrderError.EventNotSaleable => UnprocessableEntity(new { error = new { code = "EVENT_NOT_SALEABLE" } }),
            _ => StatusCode(StatusCodes.Status500InternalServerError,
                new { error = new { code = "INTERNAL_ERROR" } })
        };
    }
}
