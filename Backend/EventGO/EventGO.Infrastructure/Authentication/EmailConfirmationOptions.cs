namespace EventGO.Infrastructure.Authentication;

/// <summary>Cấu hình xác nhận email khi đăng ký (FR07, UC01 luồng 6A).</summary>
public sealed class EmailConfirmationOptions
{
    public const string SectionName = "EmailConfirmation";

    /// <summary>
    /// FR07: bật/tắt theo cấu hình. Chỉ thực sự bắt xác nhận khi gửi được email
    /// (có SMTP và ConfirmUrl), để máy chưa cấu hình SMTP vẫn đăng ký được.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Trang xác nhận của frontend, vd. https://eventgo.vn/confirm-email.</summary>
    public string ConfirmUrl { get; set; } = string.Empty;

    /// <summary>Hạn của liên kết xác nhận.</summary>
    public TimeSpan TokenLifetime { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Khoảng cách tối thiểu giữa hai lần gửi cho một tài khoản.</summary>
    public TimeSpan ResendCooldown { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Số liên kết tối đa phát cho một tài khoản trong 60 phút.</summary>
    public int MaxTokensPerHour { get; set; } = 5;

    /// <summary>Sức chứa hàng đợi yêu cầu trong bộ nhớ; đầy thì bỏ yêu cầu mới.</summary>
    public int QueueCapacity { get; set; } = 1000;
}
