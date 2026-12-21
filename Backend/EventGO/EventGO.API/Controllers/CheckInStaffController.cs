using EventGO.API.Extensions;
using EventGO.Application.Authentication;
using EventGO.Application.Events;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

/// <summary>Màn hình quét vé của Nhân viên check-in (UC21 bước 1: chọn sự kiện).</summary>
[ApiController]
[Authorize(Policy = AuthorizationPolicies.CheckInStaff)]
[Route("api/check-in")]
public sealed class CheckInStaffController : ControllerBase
{
    private readonly IEventStaffService _eventStaffService;

    public CheckInStaffController(IEventStaffService eventStaffService)
    {
        _eventStaffService = eventStaffService;
    }

    /// <summary>Sự kiện đang được phân công cho tôi, chưa kết thúc, sắp theo giờ bắt đầu.</summary>
    [HttpGet("my-events")]
    public async Task<IActionResult> GetMyEvents(CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        return Ok(await _eventStaffService.GetMyCheckInEventsAsync(userId, cancellationToken));
    }
}
