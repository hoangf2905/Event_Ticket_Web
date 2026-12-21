using EventGO.API.Extensions;
using EventGO.Application.Authentication;
using EventGO.Application.Tickets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

/// <summary>
/// Soát vé tại cổng (UC21, BR09). Quyền được kiểm tra trong service:
/// tài khoản Nhân viên check-in có phân công còn hiệu lực cho sự kiện,
/// trong khung giờ check-in.
/// </summary>
[ApiController]
[Authorize]
[Route("api/events/{eventId:guid}/check-in")]
public sealed class EventCheckInController : ControllerBase
{
    private readonly ITicketService _ticketService;

    public EventCheckInController(ITicketService ticketService)
    {
        _ticketService = ticketService;
    }

    /// <summary>Tra cứu vé theo QR hoặc mã vé, không ghi nhận check-in.</summary>
    [HttpPost("validate")]
    public async Task<IActionResult> Validate(
        Guid eventId,
        [FromBody] ValidateTicketRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = await _ticketService.ValidateTicketAsync(
            userId,
            eventId,
            request,
            cancellationToken);

        return ToResponse(result);
    }

    [HttpPost]
    public async Task<IActionResult> CheckIn(
        Guid eventId,
        [FromBody] CheckInTicketRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = await _ticketService.CheckInAsync(
            userId,
            eventId,
            request,
            cancellationToken);

        return ToResponse(result);
    }

    /// <summary>FR47: số vé đã check-in so với đã bán.</summary>
    [HttpGet("stats")]
    public async Task<IActionResult> Stats(Guid eventId, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var stats = await _ticketService.GetCheckInStatsAsync(
            userId,
            User.IsInRole(SystemRoles.PlatformAdmin),
            eventId,
            cancellationToken);

        return stats is null
            ? StatusCode(
                StatusCodes.Status403Forbidden,
                ApiError(
                    "FORBIDDEN",
                    "Chỉ nhân viên được phân công, Ban tổ chức của sự kiện hoặc Admin xem được số liệu check-in."))
            : Ok(stats);
    }

    private IActionResult ToResponse(TicketCheckInResult result) => result.Error switch
    {
        TicketCheckInError.None => Ok(result.Ticket),
        TicketCheckInError.Forbidden => StatusCode(
            StatusCodes.Status403Forbidden,
            ApiError("CHECK_IN_NOT_ASSIGNED", "Bạn chưa được phân công soát vé cho sự kiện này.")),
        TicketCheckInError.OutsideWindow => UnprocessableEntity(new
        {
            error = new { code = "CHECK_IN_OUTSIDE_WINDOW" },
            message = "Ngoài thời gian check-in của sự kiện.",
            window = new { opensAt = result.Window!.OpensAt, closesAt = result.Window.ClosesAt }
        }),
        TicketCheckInError.TicketNotFound => NotFound(
            ApiError("TICKET_NOT_FOUND", "Không hợp lệ: vé không tồn tại hoặc mã sai.")),
        TicketCheckInError.WrongEvent => UnprocessableEntity(
            ApiError("TICKET_WRONG_EVENT", "Sai sự kiện: vé này không thuộc sự kiện đang soát.")),
        TicketCheckInError.AlreadyCheckedIn => Conflict(new
        {
            error = new { code = "TICKET_ALREADY_CHECKED_IN" },
            message = "Không hợp lệ – đã sử dụng.",
            ticket = result.Ticket
        }),
        TicketCheckInError.TicketNotValid => UnprocessableEntity(new
        {
            error = new { code = "TICKET_NOT_VALID" },
            message = NotValidMessage(result.Reason),
            reason = result.Reason,
            ticket = result.Ticket
        }),
        _ => StatusCode(
            StatusCodes.Status500InternalServerError,
            ApiError("INTERNAL_ERROR", "Không thể xử lý yêu cầu."))
    };

    private static string NotValidMessage(string? reason) => reason switch
    {
        TicketNotUsableReasons.TicketCancelled => "Không hợp lệ: vé đã bị hủy.",
        TicketNotUsableReasons.OrderRefunded => "Không hợp lệ: đơn hàng đã được hoàn tiền.",
        TicketNotUsableReasons.OrderCancelled => "Không hợp lệ: đơn hàng đã bị hủy.",
        TicketNotUsableReasons.OrderNotPaid => "Không hợp lệ: đơn hàng chưa thanh toán.",
        TicketNotUsableReasons.EventCancelled => "Không hợp lệ: sự kiện đã bị hủy.",
        _ => "Không hợp lệ."
    };

    private static object ApiError(string code, string message) => new
    {
        error = new { code },
        message
    };
}
