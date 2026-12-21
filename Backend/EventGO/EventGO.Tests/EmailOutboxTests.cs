using EventGO.Application.Events;
using EventGO.Application.Organizers;
using EventGO.Infrastructure.Authentication;
using EventGO.Infrastructure.Email;
using EventGO.Infrastructure.Events;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Organizers;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EventGO.Tests;

/// <summary>
/// NFR12: email lỗi được thử lại và không chặn thao tác chính.
/// FR48: chỉ gửi sau khi dữ liệu đã commit (email nằm trong hàng đợi lưu bền).
/// FR71: gửi thất bại hẳn thì ghi lỗi vận hành.
/// </summary>
public sealed class EmailOutboxTests : IAsyncLifetime
{
    private readonly AuthApiFactory _factory = new();

    public async ValueTask InitializeAsync() => await _factory.InitializeDatabaseAsync();

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Queued_email_is_sent_and_marked_sent()
    {
        await EnqueueAsync(new OutgoingEmail(["nguoi-nhan@example.com"], ["an@example.com"], "Tiêu đề", "Nội dung"));

        Assert.Equal(1, await SendDueAsync());

        var sent = Assert.Single(_factory.EmailTransport.Sent);
        Assert.Equal(["nguoi-nhan@example.com"], sent.To);
        Assert.Equal(["an@example.com"], sent.Bcc);
        Assert.Equal("Tiêu đề", sent.Subject);
        Assert.Equal("Nội dung", sent.Body);

        var message = await SingleMessageAsync();
        Assert.NotNull(message.SentAt);
        Assert.Null(message.FailedAt);
        Assert.Equal(1, message.Attempts);
        Assert.Equal(0, await SendDueAsync());
        Assert.Single(_factory.EmailTransport.Sent);
    }

    [Fact]
    public async Task Failed_email_is_retried_later_until_sent()
    {
        await EnqueueAsync(new OutgoingEmail(["nguoi-nhan@example.com"], [], "Tiêu đề", "Nội dung"));
        _factory.EmailTransport.FailuresRemaining = 1;

        Assert.Equal(0, await SendDueAsync());
        var failed = await SingleMessageAsync();
        Assert.Null(failed.SentAt);
        Assert.Null(failed.FailedAt);
        Assert.Equal(1, failed.Attempts);
        Assert.Contains("SMTP giả lập lỗi", failed.LastError);
        Assert.True(failed.NextAttemptAt > DateTimeOffset.UtcNow);

        // Chưa tới giờ thử lại thì không gửi.
        Assert.Equal(0, await SendDueAsync());
        Assert.Empty(_factory.EmailTransport.Sent);

        await MakeDueAsync();
        Assert.Equal(1, await SendDueAsync());
        Assert.Single(_factory.EmailTransport.Sent);
        var sent = await SingleMessageAsync();
        Assert.NotNull(sent.SentAt);
        Assert.Equal(2, sent.Attempts);
    }

    [Fact]
    public async Task Email_stops_retrying_after_max_attempts()
    {
        await EnqueueAsync(new OutgoingEmail(["nguoi-nhan@example.com"], [], "Tiêu đề", "Nội dung"));
        _factory.EmailTransport.FailuresRemaining = int.MaxValue;
        var maxAttempts = new EmailOutboxOptions().MaxAttempts;

        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            await MakeDueAsync();
            Assert.Equal(0, await SendDueAsync());
        }

        var message = await SingleMessageAsync();
        Assert.Equal(maxAttempts, message.Attempts);
        Assert.NotNull(message.FailedAt);
        Assert.Null(message.SentAt);

        await MakeDueAsync();
        _factory.EmailTransport.FailuresRemaining = 0;
        Assert.Equal(0, await SendDueAsync());
        Assert.Empty(_factory.EmailTransport.Sent);
    }

    [Fact]
    public async Task Organizer_application_result_is_queued_not_sent_inline()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var notifier = new SmtpOrganizerApplicationNotifier(
            ConfiguredSmtp(),
            scope.ServiceProvider.GetRequiredService<EmailOutbox>(),
            NullLogger<SmtpOrganizerApplicationNotifier>.Instance);

        await notifier.NotifyResultAsync(new OrganizerApplicationResponse(
            Guid.NewGuid(), Guid.NewGuid(), "Nguyễn Văn A", "a@example.com", "CLB Âm nhạc HUCE",
            "clb@huce.edu.vn", "0912345678", "Mô tả", "Rejected", "Thiếu giấy tờ",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, ["Customer"]));

        Assert.Empty(_factory.EmailTransport.Sent);
        var message = await SingleMessageAsync();
        Assert.Equal("a@example.com", message.Recipients);
        Assert.Contains("bị từ chối", message.Subject);
        Assert.Contains("Thiếu giấy tờ", message.Body);
    }

    [Fact]
    public async Task Event_review_result_is_queued_to_organizers_by_bcc()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var notifier = new SmtpEventApprovalNotifier(
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            ConfiguredSmtp(),
            Options.Create(new EventApprovalOptions()),
            scope.ServiceProvider.GetRequiredService<EmailOutbox>(),
            NullLogger<SmtpEventApprovalNotifier>.Instance);

        await notifier.NotifyOrganizerAsync(new EventReviewedNotification(
            Guid.NewGuid(), "Đêm nhạc HUCE", "CLB Âm nhạc HUCE", "Approved", "Đạt",
            ["owner@example.com", "manager@example.com"]));

        Assert.Empty(_factory.EmailTransport.Sent);
        var message = await SingleMessageAsync();
        Assert.Equal(string.Empty, message.Recipients);
        Assert.Equal("owner@example.com;manager@example.com", message.BccRecipients);
        Assert.Contains("đã được duyệt", message.Subject);
    }

    private static IOptions<PasswordResetEmailOptions> ConfiguredSmtp() =>
        Options.Create(new PasswordResetEmailOptions
        {
            Host = "smtp.example.com",
            Port = 587,
            FromAddress = "no-reply@example.com"
        });

    private async Task EnqueueAsync(OutgoingEmail email)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<EmailOutbox>().EnqueueAsync(email);
    }

    private async Task<int> SendDueAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EmailOutboxProcessor>().SendDueAsync();
    }

    private async Task MakeDueAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        var message = await db.EmailOutboxMessages.SingleAsync();
        message.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
    }

    private async Task<EventGO.Domain.Entities.EmailOutboxMessage> SingleMessageAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventGoDbContext>();
        return await db.EmailOutboxMessages.AsNoTracking().SingleAsync();
    }
}
