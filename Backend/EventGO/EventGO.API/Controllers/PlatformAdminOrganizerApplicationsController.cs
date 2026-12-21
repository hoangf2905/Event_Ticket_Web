using EventGO.API.Contracts;
using EventGO.API.Extensions;
using EventGO.Application.Authentication;
using EventGO.Application.Organizers;
using EventGO.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

/// <summary>
/// FR66, UC22 luồng 4C: Admin xem, duyệt hoặc từ chối (kèm lý do) yêu cầu
/// trở thành Ban tổ chức.
/// </summary>
[ApiController]
[Route("api/admin/organizer-applications")]
[Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]
public sealed class PlatformAdminOrganizerApplicationsController : ControllerBase
{
    private readonly IOrganizerApplicationService _service;

    public PlatformAdminOrganizerApplicationsController(IOrganizerApplicationService service)
    {
        _service = service;
    }

    /// <summary>Danh sách theo trạng thái (tên enum, không phân biệt hoa thường). Mặc định Pending.</summary>
    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var filter = OrganizerApplicationStatus.Pending;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse(status, ignoreCase: true, out filter)
                || !Enum.IsDefined(filter)
                || int.TryParse(status, out _))
            {
                return BadRequest(new MessageResponse(
                    "Trạng thái yêu cầu không hợp lệ.",
                    [$"Giá trị hợp lệ: {string.Join(", ", Enum.GetNames<OrganizerApplicationStatus>())}."]));
            }
        }

        return Ok(await _service.GetForReviewAsync(filter, cancellationToken));
    }

    [HttpPost("{applicationId:guid}/approve")]
    public async Task<IActionResult> Approve(
        Guid applicationId,
        [FromBody] ReviewOrganizerApplicationRequest? request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } adminUserId)
        {
            return Unauthorized();
        }

        var result = await _service.ApproveAsync(
            applicationId,
            adminUserId,
            request?.Note,
            cancellationToken);

        return ToResponse(result);
    }

    [HttpPost("{applicationId:guid}/reject")]
    public async Task<IActionResult> Reject(
        Guid applicationId,
        [FromBody] ReviewOrganizerApplicationRequest? request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } adminUserId)
        {
            return Unauthorized();
        }

        var result = await _service.RejectAsync(
            applicationId,
            adminUserId,
            request?.Note,
            cancellationToken);

        return ToResponse(result);
    }

    private IActionResult ToResponse(OrganizerApplicationResult result) =>
        result.Error switch
        {
            OrganizerApplicationError.None => Ok(result.Data),

            OrganizerApplicationError.NotFound => NotFound(new
            {
                error = new { code = "ORGANIZER_APPLICATION_NOT_FOUND" },
                message = "Không tìm thấy yêu cầu làm Ban tổ chức."
            }),

            OrganizerApplicationError.AlreadyReviewed => Conflict(new
            {
                error = new { code = "ORGANIZER_APPLICATION_ALREADY_REVIEWED" },
                message = "Yêu cầu đã được Admin khác xử lý."
            }),

            OrganizerApplicationError.AlreadyOrganizer => Conflict(new
            {
                error = new { code = "ALREADY_ORGANIZER" },
                message = "Người nộp đang là Admin, không thể chuyển sang vai Ban tổ chức."
            }),

            OrganizerApplicationError.NoteRequired => BadRequest(new
            {
                error = new { code = "NOTE_REQUIRED" },
                message = "Vui lòng nhập lý do từ chối."
            }),

            OrganizerApplicationError.Conflict => Conflict(new
            {
                error = new { code = "CONFLICT" },
                message = "Tài khoản người nộp vừa bị thay đổi. Vui lòng tải lại và thử lại."
            }),

            _ => StatusCode(StatusCodes.Status500InternalServerError, new
            {
                error = new { code = "INTERNAL_ERROR" },
                message = "Không thể xử lý yêu cầu."
            })
        };
}
