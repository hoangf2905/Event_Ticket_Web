namespace EventGO.Application.Authentication;

/// <summary>
/// Nhận yêu cầu quên mật khẩu để xử lý ngoài request: mọi email (có hay không
/// có tài khoản) đều chỉ được xếp hàng, nên phản hồi giống nhau cả về nội dung
/// lẫn thời gian (OWASP Forgot Password Cheat Sheet).
/// </summary>
public interface IPasswordResetRequestQueue
{
    /// <summary>False khi hàng đợi đầy và yêu cầu bị bỏ.</summary>
    bool TryEnqueue(string email);
}
