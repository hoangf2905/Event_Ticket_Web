using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using EventGO.Application.Authentication;
using EventGO.Application.Authentication.Dtos;
using EventGO.Domain.Entities;
using EventGO.Infrastructure.Email;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Authentication;

/// <summary>
/// Quên và đặt lại mật khẩu (UC03) theo OWASP Forgot Password Cheat Sheet:
/// token ngẫu nhiên 256 bit chỉ lưu bản băm, hạn ngắn, dùng một lần; yêu cầu
/// không làm thay đổi tài khoản; đặt lại xong thì thu hồi mọi phiên.
/// </summary>
public sealed class PasswordResetService
{
    public const string InvalidTokenCode = "RESET_TOKEN_INVALID";

    public const string InvalidTokenMessage =
        "Liên kết đặt lại mật khẩu không hợp lệ hoặc đã hết hạn. Vui lòng yêu cầu liên kết mới.";

    private const int TokenBytes = 32;
    private const int TokenLength = 43; // Base64Url không padding của 32 byte.
    private static readonly TimeSpan RateWindow = TimeSpan.FromHours(1);
    private static readonly TimeSpan Retention = TimeSpan.FromDays(1);

    private readonly EventGoDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IPasswordResetEmailSender _emailSender;
    private readonly EmailOutbox _outbox;
    private readonly TimeProvider _time;
    private readonly PasswordResetOptions _options;
    private readonly ILogger<PasswordResetService> _logger;

    public PasswordResetService(
        EventGoDbContext db,
        UserManager<ApplicationUser> userManager,
        IPasswordResetEmailSender emailSender,
        EmailOutbox outbox,
        TimeProvider time,
        IOptions<PasswordResetOptions> options,
        ILogger<PasswordResetService> logger)
    {
        _db = db;
        _userManager = userManager;
        _emailSender = emailSender;
        _outbox = outbox;
        _time = time;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Chạy ngoài request (tác vụ nền). Email không có tài khoản hoạt động hoặc
    /// đã chạm giới hạn thì không làm gì; không bao giờ báo kết quả ra ngoài.
    /// </summary>
    public async Task ProcessRequestAsync(string email, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is null || !user.IsActive || string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var now = _time.GetUtcNow();
        var windowStart = now - RateWindow;
        var recent = await _db.PasswordResetTokens.AsNoTracking()
            .Where(x => x.UserId == user.Id && x.CreatedAt > windowStart)
            .Select(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        if (recent.Count >= _options.MaxTokensPerHour
            || recent.Any(createdAt => now - createdAt < _options.ResendCooldown))
        {
            _logger.LogInformation(
                "Password reset request for user {UserId} skipped: rate limit reached.",
                user.Id);
            return;
        }

        var rawToken = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            var expiredBefore = now - Retention;
            await _db.PasswordResetTokens
                .Where(x => x.UserId == user.Id && x.CreatedAt < expiredBefore)
                .ExecuteDeleteAsync(cancellationToken);
            // UC03 3A: gửi mã mới thì vô hiệu mã cũ.
            await _db.PasswordResetTokens
                .Where(x => x.UserId == user.Id && x.InvalidatedAt == null)
                .ExecuteUpdateAsync(
                    set => set.SetProperty(x => x.InvalidatedAt, (DateTimeOffset?)now),
                    cancellationToken);
            _db.PasswordResetTokens.Add(new PasswordResetToken
            {
                UserId = user.Id,
                TokenHash = Hash(rawToken),
                CreatedAt = now,
                ExpiresAt = now + _options.TokenLifetime
            });
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        try
        {
            await _emailSender.SendAsync(user.Email, rawToken, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // UC03 ngoại lệ 4: chỉ ghi log. Không báo người dùng vì sẽ lộ tài khoản.
            // Không ghi email hay token.
            _logger.LogError(
                exception,
                "Password reset email delivery failed for user {UserId}.",
                user.Id);
        }
    }

    public async Task<AuthOperationResult> ResetAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var token = request.Token.Trim();
        if (token.Length != TokenLength || !Base64Url.IsValid(token))
        {
            return InvalidToken();
        }

        var now = _time.GetUtcNow();
        var hash = Hash(token);
        var stored = await _db.PasswordResetTokens.AsNoTracking()
            .SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        if (stored is null || stored.InvalidatedAt is not null || stored.ExpiresAt <= now)
        {
            return InvalidToken();
        }

        var user = await _userManager.FindByIdAsync(stored.UserId.ToString());
        if (user is null || !user.IsActive)
        {
            return InvalidToken();
        }

        // Kiểm tra độ mạnh trước: mật khẩu yếu không làm mất liên kết.
        var errors = new List<string>();
        foreach (var validator in _userManager.PasswordValidators)
        {
            var validation = await validator.ValidateAsync(_userManager, user, request.NewPassword);
            errors.AddRange(validation.Errors.Select(error => error.Description));
        }

        if (errors.Count > 0)
        {
            return AuthOperationResult.Failure(errors.ToArray());
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        // Chiếm token nguyên tử: hai lần gửi cùng lúc chỉ một lần thành công.
        var claimed = await _db.PasswordResetTokens
            .Where(x => x.Id == stored.Id && x.InvalidatedAt == null && x.ExpiresAt > now)
            .ExecuteUpdateAsync(
                set => set.SetProperty(x => x.InvalidatedAt, (DateTimeOffset?)now),
                cancellationToken);
        if (claimed != 1)
        {
            return InvalidToken();
        }

        await _db.PasswordResetTokens
            .Where(x => x.UserId == user.Id && x.InvalidatedAt == null)
            .ExecuteUpdateAsync(
                set => set.SetProperty(x => x.InvalidatedAt, (DateTimeOffset?)now),
                cancellationToken);

        user.PasswordHash = _userManager.PasswordHasher.HashPassword(user, request.NewPassword);
        // Đã tự chọn mật khẩu mới: không còn mật khẩu tạm (UC01 6C).
        user.MustChangePassword = false;
        // Đã chứng minh sở hữu email: mở khóa đăng nhập và coi email đã xác nhận (FR07).
        user.EmailConfirmed = true;
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        // Đổi SecurityStamp: access token cũ bị từ chối; lưu cả các thay đổi trên.
        var update = await _userManager.UpdateSecurityStampAsync(user);
        if (!update.Succeeded)
        {
            throw new InvalidOperationException("Could not save the new password.");
        }

        await _db.RefreshTokens
            .Where(x => x.UserId == user.Id && x.RevokedAt == null)
            .ExecuteUpdateAsync(
                set => set.SetProperty(x => x.RevokedAt, (DateTimeOffset?)now),
                cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        _logger.LogInformation("Password reset completed for user {UserId}.", user.Id);
        await NotifyPasswordChangedAsync(user, now);
        return AuthOperationResult.Success();
    }

    /// <summary>
    /// Báo chủ tài khoản mật khẩu vừa đổi (OWASP). Không chứa mật khẩu hay token
    /// nên đi qua EmailOutbox để được thử lại. Lỗi ở đây không làm hỏng việc đặt lại.
    /// </summary>
    private async Task NotifyPasswordChangedAsync(ApplicationUser user, DateTimeOffset changedAt)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var vietnamTime = changedAt.ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm dd/MM/yyyy");
        var body = string.Join(
            Environment.NewLine,
            $"Mật khẩu tài khoản EventGO của bạn đã được đặt lại lúc {vietnamTime} (giờ Việt Nam).",
            "Mọi phiên đăng nhập cũ đã bị đăng xuất.",
            string.Empty,
            "Nếu không phải bạn thực hiện, hãy dùng chức năng \"Quên mật khẩu\" ngay để đặt lại mật khẩu",
            "và liên hệ bộ phận hỗ trợ EventGO.");
        try
        {
            await _outbox.EnqueueAsync(
                new OutgoingEmail([user.Email], [], "Mật khẩu EventGO đã được thay đổi", body),
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Could not queue the password changed notice for user {UserId}.",
                user.Id);
        }
    }

    private static AuthOperationResult InvalidToken() =>
        AuthOperationResult.Failure(InvalidTokenMessage) with { ErrorCode = InvalidTokenCode };

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
