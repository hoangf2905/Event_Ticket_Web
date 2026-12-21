using EventGO.API.Extensions;
using EventGO.Application.Organizers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

/// <summary>
/// FR10, UC04 luồng 3B: Khách hàng gửi yêu cầu trở thành Ban tổ chức và
/// theo dõi kết quả duyệt.
/// </summary>
[ApiController]
[Authorize]
[Route("api/organizer-applications")]
public class OrganizerApplicationsController : ControllerBase
{
    private readonly IOrganizerApplicationService _service;

    public OrganizerApplicationsController(IOrganizerApplicationService service)
    {
        _service = service;
    }

    [HttpPost]
    public async Task<IActionResult> Submit(
        [FromBody] SubmitOrganizerApplicationRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = await _service.SubmitAsync(userId, request, cancellationToken);

        return result.Error switch
        {
            OrganizerApplicationError.None =>
                StatusCode(StatusCodes.Status201Created, result.Data),

            OrganizerApplicationError.PendingExists => Conflict(new
            {
                error = new { code = "ORGANIZER_APPLICATION_PENDING" },
                message = "Bạn đã có yêu cầu làm Ban tổ chức đang chờ duyệt, không thể gửi thêm.",
                application = result.Data
            }),

            OrganizerApplicationError.AlreadyOrganizer => Conflict(new
            {
                error = new { code = "ALREADY_ORGANIZER" },
                message = "Chỉ tài khoản Khách hàng mới gửi yêu cầu làm Ban tổ chức. " +
                    "Tài khoản của bạn đã có vai trò khác (mỗi tài khoản một vai trò)."
            }),

            OrganizerApplicationError.NotFound => Unauthorized(),

            _ => StatusCode(StatusCodes.Status500InternalServerError, new
            {
                error = new { code = "INTERNAL_ERROR" },
                message = "Không thể xử lý yêu cầu."
            })
        };
    }

    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        return Ok(await _service.GetMineAsync(userId, cancellationToken));
    }
}
