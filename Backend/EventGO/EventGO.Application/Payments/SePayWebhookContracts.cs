using System.Text.Json.Serialization;

namespace EventGO.Application.Payments;

/// <summary>
/// Payload webhook tiền vào từ SePay (MBBank và các ngân hàng hỗ trợ).
/// </summary>
public sealed class SePayWebhookRequest
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("gateway")]
    public string Gateway { get; set; } = string.Empty;

    [JsonPropertyName("transactionDate")]
    public string TransactionDate { get; set; } = string.Empty;

    [JsonPropertyName("accountNumber")]
    public string AccountNumber { get; set; } = string.Empty;

    [JsonPropertyName("subAccount")]
    public string? SubAccount { get; set; }

    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("content")]
    public string? Content { get; set; }

    [JsonPropertyName("transferType")]
    public string TransferType { get; set; } = string.Empty;

    [JsonPropertyName("transferAmount")]
    public decimal TransferAmount { get; set; }

    [JsonPropertyName("accumulated")]
    public decimal? Accumulated { get; set; }

    [JsonPropertyName("referenceCode")]
    public string? ReferenceCode { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }
}

/// <summary>Phản hồi chuẩn cho SePay (cần HTTP 200 kèm success: true để ngừng retry).</summary>
public sealed record SePayWebhookResponse(
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("message")] string Message);

public sealed record SePayWebhookResult(
    int StatusCode,
    SePayWebhookResponse Body);

public interface ISePayWebhookService
{
    Task<SePayWebhookResult> HandleWebhookAsync(
        SePayWebhookRequest payload,
        string? authorizationHeader,
        CancellationToken cancellationToken = default);
}
