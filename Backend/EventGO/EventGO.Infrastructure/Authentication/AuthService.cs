using EventGO.Application.Authentication;
using EventGO.Application.Authentication.Dtos;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventGO.Infrastructure.Authentication;

public sealed class AuthService : IAuthService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly EventGoDbContext _dbContext;
    private readonly IPasswordResetRequestQueue _passwordResetQueue;
    private readonly PasswordResetService _passwordReset;
    private readonly ILogger<AuthService> _logger;
    private readonly RefreshTokenService _refreshTokens;
    private readonly EmailConfirmationService _emailConfirmation;
    private readonly IEmailConfirmationRequestQueue _emailConfirmationQueue;

    public AuthService(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        EventGoDbContext dbContext,
        IPasswordResetRequestQueue passwordResetQueue,
        PasswordResetService passwordReset,
        ILogger<AuthService> logger,
        RefreshTokenService refreshTokens,
        EmailConfirmationService emailConfirmation,
        IEmailConfirmationRequestQueue emailConfirmationQueue)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _dbContext = dbContext;
        _passwordResetQueue = passwordResetQueue;
        _passwordReset = passwordReset;
        _logger = logger;
        _refreshTokens = refreshTokens;
        _emailConfirmation = emailConfirmation;
        _emailConfirmationQueue = emailConfirmationQueue;
    }

    public async Task<AuthOperationResult<RegistrationResult>> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        var email = request.Email.Trim();
        var fullName = request.FullName.Trim();

        if (fullName.Length < 2)
        {
            return AuthOperationResult<RegistrationResult>.Failure(
                "Họ tên phải có ít nhất 2 ký tự.");
        }

        if (request.Password != request.ConfirmPassword)
        {
            return AuthOperationResult<RegistrationResult>.Failure(
                "Mật khẩu xác nhận không khớp.");
        }

        var existing = await _userManager.FindByEmailAsync(email);
        if (existing is not null && !await TryRemoveExpiredUnconfirmedAsync(existing))
        {
            return AuthOperationResult<RegistrationResult>.Failure(
                "Không thể đăng ký với thông tin đã cung cấp.");
        }

        // FR07: khi bắt xác nhận, tài khoản chỉ đăng nhập được sau khi bấm link
        // trong email. Không bắt thì coi như đã xác nhận.
        var confirmationRequired = _emailConfirmation.IsRequired;
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            IsActive = true,
            EmailConfirmed = !confirmationRequired
        };

        await using var transaction =
            await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var createResult = await _userManager.CreateAsync(
                user,
                request.Password);

            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return AuthOperationResult<RegistrationResult>.Failure(
                    createResult.Errors.Select(error => error.Description).ToArray());
            }

            var roleResult = await _userManager.AddToRoleAsync(
                user,
                SystemRoles.Customer);

            if (!roleResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                _logger.LogError(
                    "Could not assign the default system role during registration.");
                throw new InvalidOperationException(
                    "The default system role is unavailable.");
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (IsUniqueConstraintViolation(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            return AuthOperationResult<RegistrationResult>.Failure(
                "Không thể đăng ký với thông tin đã cung cấp.");
        }

        if (confirmationRequired)
        {
            // Gửi link ở tác vụ nền: SMTP chậm không làm chậm đăng ký. Hàng đợi
            // đầy thì người dùng bấm "Gửi lại" ở trang đăng ký hoặc đăng nhập.
            _emailConfirmationQueue.TryEnqueue(email);
        }

        return AuthOperationResult<RegistrationResult>.Success(
            new RegistrationResult(confirmationRequired));
    }

    public Task<AuthOperationResult> ConfirmEmailAsync(
        ConfirmEmailRequest request,
        CancellationToken cancellationToken = default) =>
        _emailConfirmation.ConfirmAsync(request.Token, cancellationToken);

    public async Task<LoginResult> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _userManager.FindByEmailAsync(
            request.Email.Trim());

        if (user is null || !user.IsActive)
        {
            return new LoginResult(null);
        }

        var result = await _signInManager.CheckPasswordSignInAsync(
            user,
            request.Password,
            lockoutOnFailure: true);

        if (!result.Succeeded)
        {
            return new LoginResult(null);
        }

        // FR07: chỉ báo chưa xác nhận khi mật khẩu đúng, nên người không biết mật
        // khẩu không dò được trạng thái tài khoản. Tắt xác nhận trong cấu hình
        // thì tài khoản đang chờ cũng đăng nhập được.
        if (_emailConfirmation.IsRequired && !user.EmailConfirmed)
        {
            return new LoginResult(null, LoginResult.EmailNotConfirmedCode);
        }

        return new LoginResult(await _refreshTokens.CreateSessionAsync(user, cancellationToken));
    }

    public Task ResendConfirmationAsync(
        ResendConfirmationRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Như quên mật khẩu: chỉ xếp hàng rồi trả về, phản hồi không lộ tài khoản.
        _emailConfirmationQueue.TryEnqueue(request.Email.Trim());
        return Task.CompletedTask;
    }

    public async Task<UserResponse?> GetCurrentUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null || !user.IsActive)
        {
            return null;
        }

        return await MapUserAsync(user);
    }

    public Task ForgotPasswordAsync(
        ForgotPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Mọi email chỉ được xếp hàng rồi trả về ngay: phản hồi giống nhau về
        // nội dung lẫn thời gian, không lộ tài khoản (OWASP). Đầy thì bỏ qua.
        _passwordResetQueue.TryEnqueue(request.Email.Trim());
        return Task.CompletedTask;
    }

    public Task<AuthOperationResult> ResetPasswordAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken = default) =>
        _passwordReset.ResetAsync(request, cancellationToken);

    public async Task<AuthOperationResult> ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null || !user.IsActive)
        {
            return AuthOperationResult.Failure("Không thể đổi mật khẩu.");
        }

        // UC01 luồng 6C: đổi mật khẩu tạm xong thì dùng hệ thống bình thường.
        // Identity lưu cờ cùng mật khẩu mới; thất bại thì trả lại giá trị cũ.
        var mustChangePassword = user.MustChangePassword;
        user.MustChangePassword = false;
        var result = await _userManager.ChangePasswordAsync(
            user,
            request.CurrentPassword,
            request.NewPassword);
        if (!result.Succeeded)
        {
            user.MustChangePassword = mustChangePassword;
        }

        if (result.Succeeded)
        {
            // Identity rotates SecurityStamp when the password hash changes.
            return AuthOperationResult.Success();
        }

        if (result.Errors.Any(error =>
            string.Equals(
                error.Code,
                "PasswordMismatch",
                StringComparison.OrdinalIgnoreCase)))
        {
            return AuthOperationResult.Failure(
                "Mật khẩu hiện tại không chính xác.");
        }

        return FailureFromIdentity(result);
    }

    public async Task<bool> LogoutAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null || !user.IsActive)
        {
            return false;
        }

        var result = await _userManager.UpdateSecurityStampAsync(user);
        return result.Succeeded;
    }

    public async Task<AuthOperationResult<UserResponse>> UpdateProfileAsync(
        Guid userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null || !user.IsActive)
        {
            return AuthOperationResult<UserResponse>.Failure(
                "Không tìm thấy tài khoản đang hoạt động.");
        }

        user.FullName = request.FullName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber)
            ? null
            : request.PhoneNumber.Trim();

        var result = await _userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            return AuthOperationResult<UserResponse>.Failure(
                result.Errors.Select(error => error.Description).ToArray());
        }

        return AuthOperationResult<UserResponse>.Success(
            await MapUserAsync(user));
    }

    private async Task<UserResponse> MapUserAsync(ApplicationUser user)
    {
        var roles = await _userManager.GetRolesAsync(user);

        return new UserResponse
        {
            Id = user.Id,
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            PhoneNumber = user.PhoneNumber,
            SystemRoles = roles.Order(StringComparer.Ordinal).ToArray(),
            CreatedAt = user.CreatedAt,
            MustChangePassword = user.MustChangePassword
        };
    }

    /// <summary>
    /// Email đã thuộc một tài khoản chưa xác nhận và link đã hết hạn: xóa tài
    /// khoản đó để đăng ký lại (người đăng ký trước có thể nhập nhầm email).
    /// Tài khoản chưa xác nhận chưa từng đăng nhập nên không có dữ liệu khác.
    /// </summary>
    private async Task<bool> TryRemoveExpiredUnconfirmedAsync(ApplicationUser user)
    {
        if (user.EmailConfirmed
            || DateTimeOffset.UtcNow - user.CreatedAt <= _emailConfirmation.TokenLifetime)
        {
            return false;
        }

        try
        {
            var deleted = await _userManager.DeleteAsync(user);
            if (deleted.Succeeded)
            {
                _logger.LogInformation(
                    "Removed expired unconfirmed account {UserId} before re-registration.",
                    user.Id);
            }

            return deleted.Succeeded;
        }
        catch (DbUpdateException exception)
        {
            _logger.LogWarning(
                exception,
                "Could not remove expired unconfirmed account {UserId}.",
                user.Id);
            return false;
        }
    }

    private static AuthOperationResult FailureFromIdentity(
        IdentityResult result) =>
        AuthOperationResult.Failure(
            result.Errors.Select(error => error.Description).ToArray());

    private static bool IsUniqueConstraintViolation(
        DbUpdateException exception) =>
        exception.InnerException is SqlException sql
            && (sql.Number == 2601 || sql.Number == 2627);
}
