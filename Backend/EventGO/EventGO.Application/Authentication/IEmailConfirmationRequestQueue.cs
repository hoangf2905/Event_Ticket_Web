namespace EventGO.Application.Authentication;

/// <summary>
/// Nhận yêu cầu gửi liên kết xác nhận email (sau đăng ký hoặc khi bấm "Gửi
/// lại") để xử lý ngoài request: SMTP chậm không làm chậm phản hồi, và phản hồi
/// "gửi lại" giống nhau dù email có tài khoản hay không.
/// </summary>
public interface IEmailConfirmationRequestQueue
{
    /// <summary>False khi hàng đợi đầy và yêu cầu bị bỏ.</summary>
    bool TryEnqueue(string email);
}
