namespace EventGO.Domain.Entities;

/// <summary>
/// Email chờ gửi (NFR12: email lỗi được thử lại). Thao tác nghiệp vụ chỉ ghi
/// vào hàng đợi; tác vụ nền gửi và thử lại khi lỗi, nên lỗi SMTP không làm
/// hỏng thao tác chính và email không mất khi máy chủ khởi động lại.
/// </summary>
public class EmailOutboxMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Địa chỉ nhận, ngăn cách bằng dấu chấm phẩy.</summary>
    public string Recipients { get; set; } = string.Empty;

    /// <summary>Địa chỉ BCC, ngăn cách bằng dấu chấm phẩy (người nhận không thấy nhau).</summary>
    public string BccRecipients { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    /// <summary>Số lần đã thử gửi.</summary>
    public int Attempts { get; set; }

    /// <summary>Thời điểm sớm nhất được thử gửi lần kế tiếp (UTC).</summary>
    public DateTimeOffset NextAttemptAt { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    /// <summary>Khác null: đã thử đủ số lần tối đa, ngừng gửi (FR71 cảnh báo lỗi vận hành).</summary>
    public DateTimeOffset? FailedAt { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
