namespace EventGO.Infrastructure.Email;

/// <summary>Một email cần gửi. Người gửi (From) lấy từ cấu hình SMTP khi gửi.</summary>
public sealed record OutgoingEmail(
    IReadOnlyList<string> To,
    IReadOnlyList<string> Bcc,
    string Subject,
    string Body);

/// <summary>Kênh gửi thực sự (SMTP). Ném ngoại lệ khi gửi lỗi để hàng đợi thử lại.</summary>
public interface IEmailTransport
{
    Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken = default);
}

public sealed class EmailOutboxOptions
{
    public const string SectionName = "EmailOutbox";

    /// <summary>Chu kỳ quét hàng đợi. 0 hoặc âm: tắt tác vụ nền.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Số lần thử tối đa trước khi ngừng và ghi lỗi vận hành (FR71).</summary>
    public int MaxAttempts { get; set; } = 5;

    public int BatchSize { get; set; } = 20;

    /// <summary>Khoảng chờ sau lần lỗi thứ n: 1, 2, 4, 8... phút, tối đa 60 phút.</summary>
    public static TimeSpan RetryDelay(int failedAttempts) =>
        TimeSpan.FromMinutes(Math.Min(60, Math.Pow(2, Math.Max(0, failedAttempts - 1))));
}
