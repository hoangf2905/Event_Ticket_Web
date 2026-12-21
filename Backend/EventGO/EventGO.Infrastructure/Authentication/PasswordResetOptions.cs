namespace EventGO.Infrastructure.Authentication;

/// <summary>Cấu hình quên mật khẩu (UC03, OWASP Forgot Password Cheat Sheet).</summary>
public sealed class PasswordResetOptions
{
    public const string SectionName = "PasswordReset";

    /// <summary>Hạn của liên kết đặt lại (UC03: 15 phút).</summary>
    public TimeSpan TokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Khoảng cách tối thiểu giữa hai lần gửi cho một tài khoản (UC03 3A: 60 giây).</summary>
    public TimeSpan ResendCooldown { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Số liên kết tối đa phát cho một tài khoản trong 60 phút (chống spam hộp thư).</summary>
    public int MaxTokensPerHour { get; set; } = 5;

    /// <summary>Sức chứa hàng đợi yêu cầu trong bộ nhớ; đầy thì bỏ yêu cầu mới.</summary>
    public int QueueCapacity { get; set; } = 1000;
}
