namespace EventGO.Application.Authentication;

/// <summary>Gửi liên kết xác nhận email khi đăng ký (FR07).</summary>
public interface IEmailConfirmationSender
{
    Task SendAsync(
        string recipientEmail,
        string token,
        CancellationToken cancellationToken = default);
}
