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

    /// <summary>
    /// Danh sách theo trạng thái (tên enum, không phân biệt hoa thường), mặc định
    /// Pending. Body là mảng của trang hiện tại; tổng số ở header X-Total-Count (NFR10).
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(List<OrganizerApplicationResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(
        [FromQuery] OrganizerApplicationReviewQuery query,
        CancellationToken cancellationToken)
    {
        var filter = OrganizerApplicationStatus.Pending;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (!Enum.TryParse(query.Status, ignoreCase: true, out filter)
                || !Enum.IsDefined(filter)
                || int.TryParse(query.Status, out _))
            {
                return BadRequest(new MessageResponse(
                    "Trạng thái yêu cầu không hợp lệ.",
                    [$"Giá trị hợp lệ: {string.Join(", ", Enum.GetNames<OrganizerApplicationStatus>())}."]));
            }
        }

        var (items, totalCount) = await _service.GetForReviewAsync(
            filter,
            query.Page,
            query.PageSize,
            cancellationToken);
        Response.Headers[EventsController.TotalCountHeader] = totalCount.ToString();
        return Ok(items);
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
                message = "Người nộp đang là Admin hoặc Nhân viên check-in, không thể chuyển sang vai Ban tổ chức."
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
