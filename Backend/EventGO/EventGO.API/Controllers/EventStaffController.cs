using System.ComponentModel.DataAnnotations;
using EventGO.API.Extensions;
using EventGO.Application.Authentication;
using EventGO.Application.Events;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

/// <summary>
/// UC20, FR42: Owner/Manager của tổ chức sở hữu sự kiện (hoặc Admin) gán và gỡ
/// tài khoản Nhân viên check-in cho sự kiện.
/// </summary>
[ApiController]
[Authorize(Policy = AuthorizationPolicies.EventStaffManager)]
[Route("api/events/{eventId:guid}/staff")]
public sealed class EventStaffController : ControllerBase
{
    private readonly IEventStaffService _eventStaffService;

    public EventStaffController(IEventStaffService eventStaffService)
    {
        _eventStaffService = eventStaffService;
    }

    [HttpGet]
    public async Task<IActionResult> Get(
        Guid eventId,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = await _eventStaffService.GetAsync(
            eventId,
            userId,
            IsPlatformAdmin,
            cancellationToken);

        return result.Error == EventStaffError.None
            ? Ok(result.Data)
            : Error(result.Error);
    }

    /// <summary>UC20 bước 3: tìm tài khoản Nhân viên check-in theo email trước khi phân công.</summary>
    [HttpGet("lookup")]
    public async Task<IActionResult> Lookup(
        Guid eventId,
        [FromQuery, Required, EmailAddress, StringLength(256)] string email,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = await _eventStaffService.LookupStaffAsync(
            eventId,
            userId,
            IsPlatformAdmin,
            email,
            cancellationToken);

        return result.Error == EventStaffError.None
            ? Ok(result.Data)
            : Error(result.Error);
    }

    [HttpPost]
    public async Task<IActionResult> Assign(
        Guid eventId,
        [FromBody] AssignEventStaffRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = await _eventStaffService.AssignAsync(
            eventId,
            userId,
            IsPlatformAdmin,
            request,
            cancellationToken);

        return result.Error == EventStaffError.None
            ? Ok(result.Data)
            : Error(result.Error);
    }

    [HttpDelete("{assignmentId:guid}")]
    public async Task<IActionResult> Revoke(
        Guid eventId,
        Guid assignmentId,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = await _eventStaffService.RevokeAsync(
            eventId,
            userId,
            IsPlatformAdmin,
            assignmentId,
            cancellationToken);

        return result.Error == EventStaffError.None
            ? Ok(result.Data)
            : Error(result.Error);
    }

    private bool IsPlatformAdmin => User.IsInRole(SystemRoles.PlatformAdmin);

    private IActionResult Error(EventStaffError error) => error switch
    {
        EventStaffError.NotFound => NotFound(ApiError(
            "EVENT_NOT_FOUND",
            "Không tìm thấy sự kiện có thể truy cập.")),
        EventStaffError.Forbidden => StatusCode(
            StatusCodes.Status403Forbidden,
            ApiError("FORBIDDEN", "Chỉ Owner hoặc Manager của tổ chức được phân công nhân viên check-in.")),
        EventStaffError.StaffNotFound => NotFound(ApiError(
            "STAFF_NOT_FOUND",
            "Không tìm thấy tài khoản Nhân viên check-in đang hoạt động với email này. " +
            "Tài khoản nhân viên do Admin cấp.")),
        EventStaffError.AlreadyAssigned => Conflict(ApiError(
            "STAFF_ALREADY_ASSIGNED",
            "Nhân viên này đã được phân công cho sự kiện.")),
        EventStaffError.EventNotAssignable => Conflict(ApiError(
            "EVENT_NOT_ASSIGNABLE",
            "Chỉ phân công cho sự kiện đã được duyệt và chưa kết thúc; " +
            "sự kiện đã kết thúc hoặc đã hủy không thay đổi phân công được.")),
        EventStaffError.AssignmentNotFound => NotFound(ApiError(
            "ASSIGNMENT_NOT_FOUND",
            "Không tìm thấy phân công.")),
        _ => StatusCode(
            StatusCodes.Status500InternalServerError,
            ApiError("INTERNAL_ERROR", "Không thể xử lý yêu cầu."))
    };

    private static object ApiError(string code, string message) => new
    {
        error = new { code },
        message
    };
}
