namespace EventGO.Infrastructure.Payments;

public sealed class PaymentGateOptions
{
    public const string SectionName = "PaymentGate";

    public string BaseUrl { get; set; } = "http://localhost:8001";

    public string Secret { get; set; } = "paymentgate_super_secret_42";

    public int TimestampToleranceSeconds { get; set; } = 300;

    public string ProviderName { get; set; } = "PaymentGate";

    public int TimeoutSeconds { get; set; } = 10;

    public string VietQrBaseUrl { get; set; } = "https://img.vietqr.io/image";

    public string FallbackBankId { get; set; } = "MB";

    public string FallbackAccountName { get; set; } = "TRINH NGOC HOANG";

    public string FallbackAccountNumber { get; set; } = "0353910608";
}
