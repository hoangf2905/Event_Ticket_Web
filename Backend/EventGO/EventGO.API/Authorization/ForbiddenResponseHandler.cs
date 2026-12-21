using EventGO.Application.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Authorization.Policy;

namespace EventGO.API.Authorization;

/// <summary>
/// 403 do policy phân quyền trả kèm body cùng định dạng lỗi của API
/// (<c>{ error: { code }, message }</c>) thay vì body rỗng, để giao diện hiện
/// được lý do (NFR16, NFR19). 401 và các trường hợp khác giữ xử lý mặc định.
/// </summary>
public sealed class ForbiddenResponseHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (!authorizeResult.Forbidden || context.Response.HasStarted)
        {
            await _default.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        var organizerRequired = policy.Requirements
            .OfType<RolesAuthorizationRequirement>()
            .Any(requirement => requirement.AllowedRoles.Contains(SystemRoles.Organizer));

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(
            organizerRequired
                ? new
                {
                    error = new { code = "ORGANIZER_REQUIRED" },
                    message = "Chỉ tài khoản Ban tổ chức đã được Admin duyệt mới thực hiện được thao tác này. " +
                        "Bạn có thể gửi yêu cầu làm Ban tổ chức trong trang tài khoản."
                }
                : new
                {
                    error = new { code = "FORBIDDEN" },
                    message = "Bạn không có quyền thực hiện thao tác này."
                });
    }
}
