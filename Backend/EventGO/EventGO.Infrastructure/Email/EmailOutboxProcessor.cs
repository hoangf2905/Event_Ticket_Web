using EventGO.Domain.Entities;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Email;

/// <summary>
/// Gửi các email đã tới giờ trong hàng đợi. Gửi lỗi thì hẹn lần sau với khoảng
/// chờ tăng dần (NFR12); thử đủ <see cref="EmailOutboxOptions.MaxAttempts"/> lần
/// thì ngừng và ghi lỗi vận hành (FR71).
/// </summary>
public sealed class EmailOutboxProcessor
{
    // Giữ chỗ email đang gửi để một tiến trình khác không gửi trùng.
    private static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(5);
    private const int MaxErrorLength = 2000;

    private readonly EventGoDbContext _dbContext;
    private readonly IEmailTransport _transport;
    private readonly TimeProvider _timeProvider;
    private readonly EmailOutboxOptions _options;
    private readonly ILogger<EmailOutboxProcessor> _logger;

    public EmailOutboxProcessor(
        EventGoDbContext dbContext,
        IEmailTransport transport,
        TimeProvider timeProvider,
        IOptions<EmailOutboxOptions> options,
        ILogger<EmailOutboxProcessor> logger)
    {
        _dbContext = dbContext;
        _transport = transport;
        _timeProvider = timeProvider;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>Trả về số email gửi thành công trong lượt này.</summary>
    public async Task<int> SendDueAsync(CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        var dueIds = await _dbContext.EmailOutboxMessages
            .AsNoTracking()
            .Where(x => x.SentAt == null && x.FailedAt == null && x.NextAttemptAt <= now)
            .OrderBy(x => x.NextAttemptAt)
            .Select(x => x.Id)
            .Take(Math.Max(1, _options.BatchSize))
            .ToListAsync(cancellationToken);

        var sent = 0;
        foreach (var id in dueIds)
        {
            var claimed = await _dbContext.EmailOutboxMessages
                .Where(x => x.Id == id && x.SentAt == null && x.FailedAt == null && x.NextAttemptAt <= now)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(x => x.NextAttemptAt, now + ClaimLease),
                    cancellationToken);
            if (claimed != 1)
            {
                continue;
            }

            var message = await _dbContext.EmailOutboxMessages
                .AsNoTracking()
                .SingleAsync(x => x.Id == id, cancellationToken);
            if (await TrySendAsync(message, cancellationToken))
            {
                sent++;
            }
        }

        return sent;
    }

    private async Task<bool> TrySendAsync(EmailOutboxMessage message, CancellationToken cancellationToken)
    {
        var attempts = message.Attempts + 1;
        try
        {
            await _transport.SendAsync(
                new OutgoingEmail(Split(message.Recipients), Split(message.BccRecipients), message.Subject, message.Body),
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var now = _timeProvider.GetUtcNow();
            var error = Truncate(exception.Message);
            if (attempts >= _options.MaxAttempts)
            {
                await _dbContext.EmailOutboxMessages
                    .Where(x => x.Id == message.Id)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(x => x.Attempts, attempts)
                            .SetProperty(x => x.LastError, error)
                            .SetProperty(x => x.FailedAt, now),
                        CancellationToken.None);
                _logger.LogError(
                    exception,
                    "Ngừng gửi email {EmailId} \"{Subject}\" sau {Attempts} lần lỗi.",
                    message.Id,
                    message.Subject,
                    attempts);
            }
            else
            {
                var nextAttemptAt = now + EmailOutboxOptions.RetryDelay(attempts);
                await _dbContext.EmailOutboxMessages
                    .Where(x => x.Id == message.Id)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(x => x.Attempts, attempts)
                            .SetProperty(x => x.LastError, error)
                            .SetProperty(x => x.NextAttemptAt, nextAttemptAt),
                        CancellationToken.None);
                _logger.LogWarning(
                    exception,
                    "Gửi email {EmailId} lỗi lần {Attempts}, thử lại lúc {NextAttemptAt}.",
                    message.Id,
                    attempts,
                    nextAttemptAt);
            }

            return false;
        }

        var sentAt = _timeProvider.GetUtcNow();
        await _dbContext.EmailOutboxMessages
            .Where(x => x.Id == message.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Attempts, attempts)
                    .SetProperty(x => x.LastError, (string?)null)
                    .SetProperty(x => x.SentAt, sentAt),
                CancellationToken.None);
        return true;
    }

    private static string[] Split(string addresses) =>
        addresses.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string Truncate(string value) =>
        value.Length <= MaxErrorLength ? value : value[..MaxErrorLength];
}
