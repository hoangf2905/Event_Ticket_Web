using EventGO.Domain.Entities;
using EventGO.Infrastructure.Persistence;

namespace EventGO.Infrastructure.Email;

/// <summary>
/// Ghi email vào hàng đợi lưu bền. Gọi sau khi thao tác nghiệp vụ đã commit
/// (FR48), tác vụ nền <see cref="EmailOutboxWorker"/> sẽ gửi và thử lại khi lỗi (NFR12).
/// </summary>
public sealed class EmailOutbox
{
    private readonly EventGoDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public EmailOutbox(EventGoDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task EnqueueAsync(OutgoingEmail email, CancellationToken cancellationToken = default)
    {
        if (email.To.Count == 0 && email.Bcc.Count == 0)
        {
            throw new ArgumentException("Email cần ít nhất một người nhận.", nameof(email));
        }

        var now = _timeProvider.GetUtcNow();
        _dbContext.EmailOutboxMessages.Add(new EmailOutboxMessage
        {
            Recipients = string.Join(';', email.To),
            BccRecipients = string.Join(';', email.Bcc),
            Subject = email.Subject,
            Body = email.Body,
            NextAttemptAt = now,
            CreatedAt = now
        });
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
