using System.ComponentModel.DataAnnotations;
using EventGO.API.Extensions;
using EventGO.Application.Authentication;
using EventGO.Application.Authentication.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

[ApiController]
[Route("api/platform-admin/users")]
[Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]
public sealed class PlatformAdminUsersController : ControllerBase
{
    private readonly IAccountAdministrationService _accountAdministration;

    public PlatformAdminUsersController(
        IAccountAdministrationService accountAdministration)
    {
        _accountAdministration = accountAdministration;
    }

    /// <summary>
    /// Danh sách toàn bộ tài khoản đã đăng ký (mới nhất lên đầu).
    /// Body là mảng trang hiện tại; tổng số ở header X-Total-Count.
    /// </summary>
    [HttpGet("list")]
    [ProducesResponseType(typeof(List<AdminUserResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] AdminUserListQuery query,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(query.Role)
            && !SystemRoles.All.Any(role => string.Equals(
                role,
                query.Role.Trim(),
                StringComparison.OrdinalIgnoreCase)))
        {
            return BadRequest(new
            {
                message = "Vai trò hệ thống không hợp lệ."
            });
        }

        var (items, totalCount) = await _accountAdministration.ListUsersAsync(
            query,
            cancellationToken);
        Response.Headers[EventsController.TotalCountHeader] = totalCount.ToString();
        return Ok(items);
    }

    [HttpGet]
    public async Task<IActionResult> FindByEmail(
        [FromQuery, Required, EmailAddress, StringLength(256)] string email,
        CancellationToken cancellationToken)
    {
        var user = await _accountAdministration.FindUserByEmailAsync(
            email,
            cancellationToken);

        return user is null
            ? NotFound(new { message = "Không tìm thấy tài khoản với email này." })
            : Ok(user);
    }

    /// <summary>
    /// UC22 luồng 4D, FR65: tạo tài khoản Nhân viên check-in hoặc Admin.
    /// Trả mật khẩu tạm một lần duy nhất; người dùng phải đổi ở lần đăng nhập đầu.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(CreateStaffAccountResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateStaffAccount(
        [FromBody] CreateStaffAccountRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await _accountAdministration.CreateStaffAccountAsync(
            actorUserId,
            request,
            cancellationToken);

        return result.Error switch
        {
            AccountAdministrationError.None => StatusCode(
                StatusCodes.Status201Created,
                new CreateStaffAccountResponse
                {
                    User = result.User!,
                    TemporaryPassword = result.TemporaryPassword!
                }),
            AccountAdministrationError.InvalidRole => BadRequest(new
            {
                error = new { code = "INVALID_ROLE" },
                message = "Chỉ tạo được tài khoản Nhân viên check-in hoặc Admin."
            }),
            AccountAdministrationError.EmailExists => Conflict(new
            {
                error = new { code = "EMAIL_EXISTS" },
                message = "Email này đã có tài khoản."
            }),
            AccountAdministrationError.ActorNotAuthorized => StatusCode(
                StatusCodes.Status403Forbidden,
                new
                {
                    error = new { code = "FORBIDDEN" },
                    message = "Bạn không còn quyền quản trị hệ thống."
                }),
            _ => Conflict(new
            {
                error = new { code = "CONFLICT" },
                message = "Không tạo được tài khoản. Vui lòng thử lại."
            })
        };
    }

    [HttpPut("{userId:guid}/system-role")]
    public async Task<IActionResult> AssignSystemRole(
        Guid userId,
        [FromBody] AssignSystemRoleRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await _accountAdministration.AssignSystemRoleAsync(
            actorUserId,
            userId,
            request.Role,
            cancellationToken);

        return MapResult(result);
    }

    [HttpPut("{userId:guid}/status")]
    public async Task<IActionResult> UpdateAccountStatus(
        Guid userId,
        [FromBody] UpdateAccountStatusRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await _accountAdministration.UpdateAccountStatusAsync(
            actorUserId,
            userId,
            request.IsActive,
            cancellationToken);

        return MapResult(result);
    }

    private IActionResult MapResult(AccountAdministrationResult result) =>
        result.Error switch
        {
            AccountAdministrationError.None => Ok(result.User),
            AccountAdministrationError.UserNotFound => NotFound(),
            AccountAdministrationError.InvalidRole => BadRequest(new
            {
                message = "Vai trò hệ thống không hợp lệ."
            }),
            AccountAdministrationError.SelfModificationNotAllowed =>
                Conflict(new
                {
                    message =
                        "Không thể thay đổi vai trò hoặc trạng thái của chính mình."
                }),
            AccountAdministrationError.ActorNotAuthorized =>
                StatusCode(StatusCodes.Status403Forbidden, new
                {
                    message = "Bạn không còn quyền quản trị hệ thống."
                }),
            AccountAdministrationError.LastPlatformAdmin => Conflict(new
            {
                message = "Không thể tước quyền Admin cuối cùng của hệ thống."
            }),
            AccountAdministrationError.OwnsActiveOrganizations => Conflict(new
            {
                message =
                    "Tài khoản đang là Owner của tổ chức. " +
                    "Hãy chuyển quyền Owner trước khi khóa."
            }),
            _ => Conflict(new
            {
                message = "Tài khoản đã thay đổi. Vui lòng thử lại."
            })
        };

    private bool TryGetCurrentUserId(out Guid userId)
    {
        userId = User.GetUserId() ?? Guid.Empty;
        return userId != Guid.Empty;
    }
}
