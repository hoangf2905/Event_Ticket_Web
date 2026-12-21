namespace EventGO.Domain.Entities;

/// <summary>
/// Mã đặt lại mật khẩu (UC03). Chỉ lưu bản băm SHA-256 của token gửi qua email;
/// dùng một lần, có hạn. InvalidatedAt: đã dùng hoặc bị thay bởi mã mới.
/// </summary>
public sealed class PasswordResetToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? InvalidatedAt { get; set; }
}
