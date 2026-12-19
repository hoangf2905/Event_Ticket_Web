using System.Net.Http.Json;
using System.Text.Json.Serialization;
using EventGO.Application.Payments;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Payments;

public sealed class HttpPaymentGatewayClient : IPaymentGatewayClient
{
    private readonly HttpClient _httpClient;
    private readonly PaymentGateOptions _options;

    public HttpPaymentGatewayClient(
        HttpClient httpClient,
        IOptions<PaymentGateOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public async Task<PaymentGateBuildResult> CreateBuildPaymentAsync(
        string bookingId,
        long amount,
        long timestamp,
        string signature,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{baseUrl}/api/paymentgate/createbuildpayment");
        request.Headers.TryAddWithoutValidation("X-Signature", signature);
        request.Content = JsonContent.Create(new CreateBuildPaymentPayload(
            bookingId,
            amount,
            timestamp));

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new PaymentGatewayException(
                $"Không kết nối được PaymentGate ({_options.BaseUrl}).",
                isUnavailable: true,
                innerException: ex);
        }

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new PaymentGatewayException(
                $"PaymentGate từ chối yêu cầu ({(int)response.StatusCode}): {body}",
                isUnavailable: false,
                statusCode: (int)response.StatusCode);
        }

        var result = await response.Content.ReadFromJsonAsync<CreateBuildPaymentResponsePayload>(
            cancellationToken: cancellationToken);

        if (result is null || string.IsNullOrWhiteSpace(result.BuildId))
        {
            throw new PaymentGatewayException(
                "Phản hồi từ PaymentGate không hợp lệ.",
                isUnavailable: false);
        }

        return new PaymentGateBuildResult(
            result.BuildId,
            result.BankId,
            result.AccountName,
            result.AccountNumber,
            result.Message ?? string.Empty);
    }

    public async Task TriggerCallbackAsync(
        string buildId,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{baseUrl}/api/paymentgate/callback");
        request.Content = JsonContent.Create(new TriggerCallbackPayload(buildId));

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new PaymentGatewayException(
                $"Không kết nối được PaymentGate ({_options.BaseUrl}).",
                isUnavailable: true,
                innerException: ex);
        }

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new PaymentGatewayException(
                $"PaymentGate không thể kích hoạt callback ({(int)response.StatusCode}): {body}",
                isUnavailable: false,
                statusCode: (int)response.StatusCode);
        }
    }

    private sealed record CreateBuildPaymentPayload(
        [property: JsonPropertyName("booking_id")] string BookingId,
        [property: JsonPropertyName("amount")] long Amount,
        [property: JsonPropertyName("timestamp")] long Timestamp);

    private sealed record TriggerCallbackPayload(
        [property: JsonPropertyName("build_id")] string BuildId);

    private sealed class CreateBuildPaymentResponsePayload
    {
        [JsonPropertyName("build_id")]
        public string BuildId { get; set; } = string.Empty;

        [JsonPropertyName("bank_id")]
        public string BankId { get; set; } = string.Empty;

        [JsonPropertyName("account_name")]
        public string AccountName { get; set; } = string.Empty;

        [JsonPropertyName("account_number")]
        public string AccountNumber { get; set; } = string.Empty;

        [JsonPropertyName("message")]
        public string? Message { get; set; }
    }
}
