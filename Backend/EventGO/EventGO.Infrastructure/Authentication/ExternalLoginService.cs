using EventGO.Application.Authentication;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Authentication;

/// <summary>
/// Quyết định tài khoản sau khi Google/Facebook xác thực người dùng.
/// Đã có liên kết → tài khoản đó. Email mới → tạo tài khoản Customer đã xác nhận, không mật khẩu.
/// Email đã có tài khoản: Google tự nối (trừ Admin, Staff, tài khoản mật khẩu tạm);
/// Facebook không tự nối.
/// </summary>
public sealed class ExternalLoginService(
    UserManager<ApplicationUser> users,
    EventGoDbContext dbContext,
    RefreshTokenService refreshTokens,
    ExternalIdentityClient client,
    IOptions<ExternalLoginOptions> options,
    ILogger<ExternalLoginService> logger) : IExternalLoginService
{
    private const int FullNameMaxLength = 150;

    // Tài khoản do Admin cấp không được nối tự động qua mạng xã hội.
    private static readonly string[] InternalRoles = [SystemRoles.PlatformAdmin, SystemRoles.CheckInStaff];

    private readonly ExternalLoginOptions _options = options.Value;

    public IReadOnlyList<ExternalProviderResponse> GetProviders()
    {
        var providers = new List<ExternalProviderResponse>();
        if (_options.IsEnabled(ExternalLoginOptions.GoogleProvider))
        {
            providers.Add(new ExternalProviderResponse(
                ExternalLoginOptions.GoogleProvider,
                ExternalIdentityClient.GoogleAuthorizationUrl(_options)));
        }

        if (_options.IsEnabled(ExternalLoginOptions.FacebookProvider))
        {
            providers.Add(new ExternalProviderResponse(
                ExternalLoginOptions.FacebookProvider,
                ExternalIdentityClient.FacebookAuthorizationUrl(_options)));
        }

        return providers;
    }

    public async Task<ExternalLoginResult> SignInAsync(
        string provider,
        string code,
        CancellationToken cancellationToken = default)
    {
        var key = provider.Trim().ToLowerInvariant();
        if (!_options.IsEnabled(key))
        {
            return ExternalLoginResult.Fail(ExternalLoginResult.ProviderUnavailableCode);
        }

        var identity = await client.ExchangeAsync(key, code, cancellationToken);
        if (identity is null)
        {
            return ExternalLoginResult.Fail(ExternalLoginResult.LoginFailedCode);
        }

        var loginProvider = LoginProviderName(key);
        var linked = await users.FindByLoginAsync(loginProvider, identity.ProviderKey);
        if (linked is not null)
        {
            return await SessionAsync(linked, cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(identity.Email) || !identity.EmailVerified)
        {
            return ExternalLoginResult.Fail(ExternalLoginResult.EmailMissingCode);
        }

        var email = identity.Email.Trim();
        var existing = await users.FindByEmailAsync(email);
        if (existing is null)
        {
            return await CreateAsync(email, identity, loginProvider, cancellationToken);
        }

        if (!existing.IsActive || await users.IsLockedOutAsync(existing))
        {
            return ExternalLoginResult.Fail(ExternalLoginResult.LoginFailedCode);
        }

        if (key != ExternalLoginOptions.GoogleProvider
            || existing.MustChangePassword
            || (await users.GetRolesAsync(existing)).Any(role =>
                InternalRoles.Contains(role, StringComparer.OrdinalIgnoreCase)))
        {
            return ExternalLoginResult.Fail(ExternalLoginResult.AccountExistsCode);
        }

        return await LinkAsync(existing, identity, loginProvider, cancellationToken);
    }

    private async Task<ExternalLoginResult> SessionAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        if (!user.IsActive || await users.IsLockedOutAsync(user))
        {
            return ExternalLoginResult.Fail(ExternalLoginResult.LoginFailedCode);
        }

        return new ExternalLoginResult(await refreshTokens.CreateSessionAsync(user, cancellationToken));
    }

    private async Task<ExternalLoginResult> CreateAsync(
        string email,
        ExternalIdentity identity,
        string loginProvider,
        CancellationToken cancellationToken)
    {
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = DisplayName(identity.Name, email),
            IsActive = true,
            // Nhà cung cấp đã xác minh email nên không gửi link xác nhận.
            EmailConfirmed = true
        };

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            if (!Succeeded(await users.CreateAsync(user), "create user")
                || !Succeeded(await users.AddToRoleAsync(user, SystemRoles.Customer), "assign role")
                || !Succeeded(await users.AddLoginAsync(user, LoginInfo(loginProvider, identity)), "add login"))
            {
                await transaction.RollbackAsync(cancellationToken);
                return ExternalLoginResult.Fail(ExternalLoginResult.LoginFailedCode);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Hai yêu cầu song song cùng email/tài khoản: bên thua thử lại sẽ vào bằng liên kết.
            await transaction.RollbackAsync(cancellationToken);
            return ExternalLoginResult.Fail(ExternalLoginResult.LoginFailedCode);
        }

        return new ExternalLoginResult(await refreshTokens.CreateSessionAsync(user, cancellationToken));
    }

    private async Task<ExternalLoginResult> LinkAsync(
        ApplicationUser user,
        ExternalIdentity identity,
        string loginProvider,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            if (!user.EmailConfirmed)
            {
                // Chặn chiếm trước: ai đó đăng ký trước bằng email này với mật khẩu của họ
                // nhưng chưa xác nhận. Chủ email thật (Google) nhận tài khoản, mật khẩu cũ bị xóa
                // (đổi security stamp nên phiên cũ cũng mất hiệu lực).
                user.EmailConfirmed = true;
                var updated = await users.HasPasswordAsync(user)
                    ? await users.RemovePasswordAsync(user)
                    : await users.UpdateAsync(user);
                if (!Succeeded(updated, "confirm unconfirmed account"))
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return ExternalLoginResult.Fail(ExternalLoginResult.LoginFailedCode);
                }
            }

            if (!Succeeded(await users.AddLoginAsync(user, LoginInfo(loginProvider, identity)), "add login"))
            {
                await transaction.RollbackAsync(cancellationToken);
                return ExternalLoginResult.Fail(ExternalLoginResult.LoginFailedCode);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return ExternalLoginResult.Fail(ExternalLoginResult.LoginFailedCode);
        }

        return new ExternalLoginResult(await refreshTokens.CreateSessionAsync(user, cancellationToken));
    }

    private bool Succeeded(IdentityResult result, string step)
    {
        if (!result.Succeeded)
        {
            logger.LogWarning(
                "External login could not {Step}: {Errors}",
                step,
                string.Join(", ", result.Errors.Select(error => error.Code)));
        }

        return result.Succeeded;
    }

    private static string LoginProviderName(string provider) =>
        provider == ExternalLoginOptions.GoogleProvider ? "Google" : "Facebook";

    private static UserLoginInfo LoginInfo(string loginProvider, ExternalIdentity identity) =>
        new(loginProvider, identity.ProviderKey, loginProvider);

    private static string DisplayName(string? name, string email)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length < 2)
        {
            trimmed = email[..email.IndexOf('@')];
        }

        return trimmed.Length > FullNameMaxLength ? trimmed[..FullNameMaxLength] : trimmed;
    }
}
