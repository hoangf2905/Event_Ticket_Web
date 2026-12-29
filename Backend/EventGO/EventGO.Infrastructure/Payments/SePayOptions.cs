namespace EventGO.Infrastructure.Payments;

/// <summary>
/// Cấu hình nhận webhook thanh toán qua SePay (liên kết MB Bank bằng API Key).
/// Đọc từ user-secrets hoặc biến môi trường SePay__ApiKey; không commit khóa thật.
/// </summary>
public sealed class SePayOptions
{
    public const string SectionName = "SePay";

    public string ApiKey { get; set; } = string.Empty;

    public string BankId { get; set; } = "MB";

    public string AccountNumber { get; set; } = string.Empty;

    public string AccountName { get; set; } = string.Empty;

    public string ProviderName { get; set; } = "SePay";

    public bool IsConfigured() => !string.IsNullOrWhiteSpace(ApiKey);
}
