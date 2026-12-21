using Microsoft.AspNetCore.Identity;

namespace EventGO.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public ApplicationUser()
    {
        Id = Guid.NewGuid();
        SecurityStamp = Guid.NewGuid().ToString();
    }

    public string FullName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Tài khoản do Admin cấp bằng mật khẩu tạm: phải đổi mật khẩu trước khi
    /// dùng hệ thống (UC01 luồng 6C, UC22 luồng 4D). Tắt khi đổi hoặc đặt lại mật khẩu.
    /// </summary>
    public bool MustChangePassword { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
        = DateTimeOffset.UtcNow;
}