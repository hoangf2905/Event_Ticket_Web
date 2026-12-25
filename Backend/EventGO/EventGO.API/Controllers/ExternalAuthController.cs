using EventGO.Application.Authentication;
using EventGO.Application.Authentication.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EventGO.API.Controllers;

/// <summary>Đăng ký / đăng nhập bằng Google hoặc Facebook.</summary>
[ApiController]
[Route("api/auth/external")]
public sealed class ExternalAuthController(IExternalLoginService externalLogin) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("providers")]
    [ProducesResponseType(typeof(IReadOnlyList<ExternalProviderResponse>), StatusCodes.Status200OK)]
    public IActionResult Providers() => Ok(externalLogin.GetProviders());

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("{provider}")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> SignIn(
        string provider,
        [FromBody] ExternalLoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await externalLogin.SignInAsync(provider, request.Code, cancellationToken);
        if (result.Response is not null)
        {
            return Ok(result.Response);
        }

        return result.ErrorCode switch
        {
            ExternalLoginResult.ProviderUnavailableCode => NotFound(Error(
                result.ErrorCode,
                "Phương thức đăng nhập này chưa được hỗ trợ.")),
            ExternalLoginResult.AccountExistsCode => Conflict(Error(
                result.ErrorCode,
                "Email này đã có tài khoản EventGO. Hãy đăng nhập bằng mật khẩu.")),
            ExternalLoginResult.EmailMissingCode => BadRequest(Error(
                result.ErrorCode,
                "Tài khoản này không cung cấp email đã xác minh. Vui lòng đăng ký bằng email.")),
            _ => BadRequest(Error(
                ExternalLoginResult.LoginFailedCode,
                "Không thể đăng nhập bằng tài khoản này. Vui lòng thử lại."))
        };
    }

    private static object Error(string code, string message) => new { error = new { code }, message };
}
