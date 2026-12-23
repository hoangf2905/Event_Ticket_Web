using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using EventGO.Application.Authentication;
using EventGO.Domain.Entities;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Authentication;

/// <summary>
/// Xác nhận email khi đăng ký (FR07, UC01 luồng 6A), cùng cách làm với quên mật
/// khẩu: token ngẫu nhiên 256 bit chỉ lưu bản băm, có hạn, dùng một lần; gửi
/// link mới thì link cũ hết hiệu lực.
/// </summary>
public sealed class EmailConfirmationService
{
    public const string InvalidTokenCode = "CONFIRM_TOKEN_INVALID";

    public const string InvalidTokenMessage =
        "Liên kết xác nhận email không hợp lệ hoặc đã hết hạn. Vui lòng yêu cầu gửi lại liên kết.";

    private const int TokenBytes = 32;
    private const int TokenLength = 43; // Base64Url không padding của 32 byte.
    private static readonly TimeSpan RateWindow = TimeSpan.FromHours(1);
    private static readonly TimeSpan Retention = TimeSpan.FromDays(1);

    private readonly EventGoDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IEmailConfirmationSender _sender;
    private readonly TimeProvider _time;
    private readonly EmailConfirmationOptions _options;
    private readonly PasswordResetEmailOptions _smtp;
    private readonly ILogger<EmailConfirmationService> _logger;

    public EmailConfirmationService(
        EventGoDbContext db,
        UserManager<ApplicationUser> userManager,
        IEmailConfirmationSender sender,
        TimeProvider time,
        IOptions<EmailConfirmationOptions> options,
        IOptions<PasswordResetEmailOptions> smtp,
        ILogger<EmailConfirmationService> logger)
    {
        _db = db;
        _userManager = userManager;
        _sender = sender;
        _time = time;
        _options = options.Value;
        _smtp = smtp.Value;
        _logger = logger;
    }

    /// <summary>
    /// Có bắt xác nhận email không: bật trong cấu hình và gửi được email (có SMTP
    /// và ConfirmUrl). Thiếu cấu hình thì không bắt, tránh tạo tài khoản không
    /// bao giờ đăng nhập được.
    /// </summary>
    public bool IsRequired => IsRequiredBy(_options, _smtp);

    /// <summary>Hạn của liên kết; tài khoản chưa xác nhận quá hạn này được đăng ký lại.</summary>
    public TimeSpan TokenLifetime => _options.TokenLifetime;

    public static bool IsRequiredBy(EmailConfirmationOptions options, PasswordResetEmailOptions smtp) =>
        options.Enabled
        && smtp.IsSmtpConfigured()
        && Uri.TryCreate(options.ConfirmUrl, UriKind.Absolute, out _);

    /// <summary>
    /// Chạy ngoài request (tác vụ nền). Email không có tài khoản hoạt động chưa
    /// xác nhận, hoặc đã chạm giới hạn gửi, thì không làm gì.
    /// </summary>
    public async Task ProcessRequestAsync(string email, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is null || !user.IsActive || user.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var now = _time.GetUtcNow();
        var windowStart = now - RateWindow;
        var recent = await _db.EmailConfirmationTokens.AsNoTracking()
            .Where(x => x.UserId == user.Id && x.CreatedAt > windowStart)
            .Select(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        if (recent.Count >= _options.MaxTokensPerHour
            || recent.Any(createdAt => now - createdAt < _options.ResendCooldown))
        {
            _logger.LogInformation(
                "Email confirmation request for user {UserId} skipped: rate limit reached.",
                user.Id);
            return;
        }

        var rawToken = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            var prunedBefore = now - _options.TokenLifetime - Retention;
            await _db.EmailConfirmationTokens
                .Where(x => x.UserId == user.Id && x.CreatedAt < prunedBefore)
                .ExecuteDeleteAsync(cancellationToken);
            // Gửi link mới thì vô hiệu link cũ.
            await _db.EmailConfirmationTokens
                .Where(x => x.UserId == user.Id && x.InvalidatedAt == null)
                .ExecuteUpdateAsync(
                    set => set.SetProperty(x => x.InvalidatedAt, (DateTimeOffset?)now),
                    cancellationToken);
            _db.EmailConfirmationTokens.Add(new EmailConfirmationToken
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
            await _sender.SendAsync(user.Email, rawToken, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Không ghi email hay token. Người dùng bấm "Gửi lại" để thử lần nữa.
            _logger.LogError(
                exception,
                "Email confirmation delivery failed for user {UserId}.",
                user.Id);
        }
    }

    public async Task<AuthOperationResult> ConfirmAsync(string token, CancellationToken cancellationToken)
    {
        token = token.Trim();
        if (token.Length != TokenLength || !Base64Url.IsValid(token))
        {
            return InvalidToken();
        }

        var now = _time.GetUtcNow();
        var hash = Hash(token);
        var stored = await _db.EmailConfirmationTokens.AsNoTracking()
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

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        // Chiếm token nguyên tử: hai lần bấm cùng lúc chỉ một lần thành công.
        var claimed = await _db.EmailConfirmationTokens
            .Where(x => x.Id == stored.Id && x.InvalidatedAt == null && x.ExpiresAt > now)
            .ExecuteUpdateAsync(
                set => set.SetProperty(x => x.InvalidatedAt, (DateTimeOffset?)now),
                cancellationToken);
        if (claimed != 1)
        {
            return InvalidToken();
        }

        await _db.EmailConfirmationTokens
            .Where(x => x.UserId == user.Id && x.InvalidatedAt == null)
            .ExecuteUpdateAsync(
                set => set.SetProperty(x => x.InvalidatedAt, (DateTimeOffset?)now),
                cancellationToken);

        user.EmailConfirmed = true;
        var update = await _userManager.UpdateAsync(user);
        if (!update.Succeeded)
        {
            throw new InvalidOperationException("Could not mark the email as confirmed.");
        }

        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Email confirmed for user {UserId}.", user.Id);
        return AuthOperationResult.Success();
    }

    private static AuthOperationResult InvalidToken() =>
        AuthOperationResult.Failure(InvalidTokenMessage) with { ErrorCode = InvalidTokenCode };

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
