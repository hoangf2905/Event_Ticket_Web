using EventGO.Application.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace EventGO.API.Authorization;

/// <summary>
/// UC01 luồng 6C, UC22 luồng 4D: tài khoản do Admin cấp phải đổi mật khẩu tạm
/// trước khi dùng hệ thống. Trong lúc đó chỉ gọi được các API để đổi mật khẩu,
/// xem thông tin của mình và đăng xuất; API khác trả 403 PASSWORD_CHANGE_REQUIRED.
/// Endpoint công khai (AllowAnonymous) không bị chặn vì không cần token vẫn gọi được.
/// </summary>
public sealed class PasswordChangeRequiredMiddleware
{
    private static readonly (string Method, string Path)[] AllowedEndpoints =
    [
        (HttpMethods.Post, "/api/auth/change-password"),
        (HttpMethods.Post, "/api/auth/logout"),
        (HttpMethods.Get, "/api/auth/me"),
        (HttpMethods.Post, "/api/auth/refresh-token")
    ];

    private readonly RequestDelegate _next;

    public PasswordChangeRequiredMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.User.HasClaim(AuthClaimTypes.PasswordChangeRequired, "true")
            || IsAllowed(context))
        {
            await _next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new
        {
            error = new { code = "PASSWORD_CHANGE_REQUIRED" },
            message = "Bạn cần đổi mật khẩu tạm trước khi sử dụng hệ thống."
        });
    }

    private static bool IsAllowed(HttpContext context)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            return true;
        }

        var path = context.Request.Path.Value?.TrimEnd('/') ?? string.Empty;
        return AllowedEndpoints.Any(allowed =>
            HttpMethods.Equals(allowed.Method, context.Request.Method)
            && string.Equals(allowed.Path, path, StringComparison.OrdinalIgnoreCase));
    }
}
