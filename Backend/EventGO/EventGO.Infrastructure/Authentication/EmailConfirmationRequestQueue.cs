using System.Threading.Channels;
using EventGO.Application.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Authentication;

/// <summary>
/// Hàng đợi yêu cầu gửi liên kết xác nhận email trong bộ nhớ. Không lưu bền:
/// server khởi động lại thì yêu cầu đang chờ mất, người dùng bấm "Gửi lại".
/// Không dùng EmailOutbox vì outbox giữ nội dung email (có liên kết) trong CSDL.
/// </summary>
public sealed class ChannelEmailConfirmationRequestQueue : IEmailConfirmationRequestQueue
{
    private readonly Channel<string> _channel;
    private readonly ILogger<ChannelEmailConfirmationRequestQueue> _logger;

    public ChannelEmailConfirmationRequestQueue(
        IOptions<EmailConfirmationOptions> options,
        ILogger<ChannelEmailConfirmationRequestQueue> logger)
    {
        _logger = logger;
        _channel = Channel.CreateBounded<string>(new BoundedChannelOptions(
            Math.Max(1, options.Value.QueueCapacity))
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true
        });
    }

    public ChannelReader<string> Reader => _channel.Reader;

    public bool TryEnqueue(string email)
    {
        if (_channel.Writer.TryWrite(email))
        {
            return true;
        }

        // Không ghi email vào log.
        _logger.LogWarning("Email confirmation request queue is full; request dropped.");
        return false;
    }
}

/// <summary>
/// Xử lý tuần tự từng yêu cầu: một tài khoản không thể nhận hai liên kết trong
/// khoảng chờ dù yêu cầu đến cùng lúc.
/// </summary>
public sealed class EmailConfirmationRequestWorker(
    ChannelEmailConfirmationRequestQueue queue,
    IServiceScopeFactory scopes,
    IOptions<EmailConfirmationOptions> options,
    IOptions<PasswordResetEmailOptions> smtp,
    ILogger<EmailConfirmationRequestWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.Enabled && !EmailConfirmationService.IsRequiredBy(options.Value, smtp.Value))
        {
            logger.LogWarning(
                "Email confirmation is enabled but SMTP or EmailConfirmation:ConfirmUrl is not configured; new accounts are created without email confirmation.");
        }

        try
        {
            await foreach (var email in queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<EmailConfirmationService>()
                        .ProcessRequestAsync(email, stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError(exception, "Processing an email confirmation request failed.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
