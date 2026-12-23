using EventGO.API.Extensions;
using EventGO.Application.Authentication;
using EventGO.Application.Authentication.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EventGO.API.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly IRefreshTokenService _refreshTokens;

    public AuthController(IAuthService authService, IRefreshTokenService refreshTokens)
    {
        _authService = authService;
        _refreshTokens = refreshTokens;
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("refresh-token")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var response = await _refreshTokens.RefreshAsync(request.RefreshToken, cancellationToken);
        return response is null
            ? Unauthorized(new { message = "Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại." })
            : Ok(response);
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("register")]
    public async Task<IActionResult> Register(
        [FromBody] RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.RegisterAsync(
            request,
            cancellationToken);

        if (!result.Succeeded)
        {
            return BadRequest(new
            {
                message = "Đăng ký không thành công.",
                errors = result.Errors
            });
        }

        var confirmationRequired = result.Value!.EmailConfirmationRequired;
        return StatusCode(StatusCodes.Status201Created, new
        {
            message = confirmationRequired
                ? "Đăng ký thành công. Vui lòng mở email và bấm liên kết xác nhận để kích hoạt tài khoản."
                : "Đăng ký thành công. Bạn có thể đăng nhập.",
            emailConfirmationRequired = confirmationRequired
        });
    }

    /// <summary>
    /// Gửi lại liên kết xác nhận email. Luôn 202 với cùng một câu để không lộ
    /// email nào đã có tài khoản.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("resend-confirmation")]
    public async Task<IActionResult> ResendConfirmation(
        [FromBody] ResendConfirmationRequest request,
        CancellationToken cancellationToken)
    {
        await _authService.ResendConfirmationAsync(request, cancellationToken);

        return Accepted(new
        {
            message =
                "Nếu email này đang chờ xác nhận, liên kết xác nhận mới sẽ được gửi."
        });
    }

    /// <summary>FR07, UC01 luồng 6A: xác nhận email bằng token trong liên kết.</summary>
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("confirm-email")]
    public async Task<IActionResult> ConfirmEmail(
        [FromBody] ConfirmEmailRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.ConfirmEmailAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            return BadRequest(new
            {
                error = new { code = result.ErrorCode },
                message = result.Errors.FirstOrDefault()
            });
        }

        return Ok(new
        {
            message = "Xác nhận email thành công. Bạn có thể đăng nhập."
        });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.LoginAsync(
            request,
            cancellationToken);

        if (result.ErrorCode == LoginResult.EmailNotConfirmedCode)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                error = new { code = result.ErrorCode },
                message =
                    "Email chưa được xác nhận. Vui lòng mở email và bấm liên kết xác nhận, " +
                    "hoặc gửi lại liên kết."
            });
        }

        if (result.Response is not { } response)
        {
            return Unauthorized(new
            {
                message =
                    "Đăng nhập không thành công. " +
                    "Kiểm tra thông tin hoặc thử lại sau."
            });
        }

        return Ok(response);
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(UserResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        var user = await _authService.GetCurrentUserAsync(
            userId,
            cancellationToken);

        if (user is null)
        {
            return Unauthorized();
        }

        return Ok(user);
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        await _authService.ForgotPasswordAsync(request, cancellationToken);

        return Accepted(new
        {
            message =
                "Nếu tài khoản tồn tại, hướng dẫn đặt lại mật khẩu sẽ được gửi."
        });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.ResetPasswordAsync(
            request,
            cancellationToken);

        if (!result.Succeeded && result.ErrorCode is { } code)
        {
            return BadRequest(new
            {
                error = new { code },
                message = result.Errors.FirstOrDefault()
            });
        }

        if (!result.Succeeded)
        {
            return BadRequest(new
            {
                message = "Không thể đặt lại mật khẩu.",
                errors = result.Errors
            });
        }

        return Ok(new
        {
            message = "Đặt lại mật khẩu thành công. Vui lòng đăng nhập lại."
        });
    }

    [Authorize]
    [EnableRateLimiting("auth")]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _authService.ChangePasswordAsync(
            userId,
            request,
            cancellationToken);

        if (!result.Succeeded)
        {
            return BadRequest(new
            {
                message = "Không thể đổi mật khẩu.",
                errors = result.Errors
            });
        }

        return Ok(new
        {
            message = "Đổi mật khẩu thành công. Vui lòng đăng nhập lại."
        });
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        var succeeded = await _authService.LogoutAsync(
            userId,
            cancellationToken);

        return succeeded ? NoContent() : Unauthorized();
    }

    [Authorize]
    [HttpPut("me")]
    [ProducesResponseType(typeof(UserResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateProfile(
        [FromBody] UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _authService.UpdateProfileAsync(
            userId,
            request,
            cancellationToken);

        if (!result.Succeeded || result.Value is null)
        {
            return BadRequest(new
            {
                message = "Không thể cập nhật hồ sơ.",
                errors = result.Errors
            });
        }

        return Ok(result.Value);
    }

    private bool TryGetCurrentUserId(out Guid userId)
    {
        userId = User.GetUserId() ?? Guid.Empty;
        return userId != Guid.Empty;
    }
}
