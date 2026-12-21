using System.Threading.Channels;
using EventGO.Application.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Authentication;

/// <summary>
/// Hàng đợi yêu cầu quên mật khẩu trong bộ nhớ. Không lưu bền: server khởi động
/// lại thì yêu cầu đang chờ mất, người dùng bấm "Gửi lại". Chủ ý không dùng
/// EmailOutbox vì outbox giữ nội dung email (có liên kết đặt lại) trong CSDL.
/// </summary>
public sealed class ChannelPasswordResetRequestQueue : IPasswordResetRequestQueue
{
    private readonly Channel<string> _channel;
    private readonly ILogger<ChannelPasswordResetRequestQueue> _logger;

    public ChannelPasswordResetRequestQueue(
        IOptions<PasswordResetOptions> options,
        ILogger<ChannelPasswordResetRequestQueue> logger)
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
        _logger.LogWarning("Password reset request queue is full; request dropped.");
        return false;
    }
}

/// <summary>
/// Xử lý tuần tự từng yêu cầu: một tài khoản không thể nhận hai liên kết trong
/// khoảng chờ dù yêu cầu đến cùng lúc.
/// </summary>
public sealed class PasswordResetRequestWorker(
    ChannelPasswordResetRequestQueue queue,
    IServiceScopeFactory scopes,
    ILogger<PasswordResetRequestWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var email in queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<PasswordResetService>()
                        .ProcessRequestAsync(email, stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError(exception, "Processing a password reset request failed.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
