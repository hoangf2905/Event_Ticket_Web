namespace EventGO.Application.Authentication;

public static class AuthClaimTypes
{
    /// <summary>
    /// Gắn vào người dùng lúc xác thực token khi tài khoản còn phải đổi mật khẩu tạm.
    /// Đọc từ database mỗi request, không nằm trong JWT, nên làm mới token không lách được.
    /// </summary>
    public const string PasswordChangeRequired = "pwd_change";
}
