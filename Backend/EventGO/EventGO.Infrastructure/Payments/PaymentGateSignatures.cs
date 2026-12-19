using System.Security.Cryptography;
using System.Text;

namespace EventGO.Infrastructure.Payments;

public static class PaymentGateSignatures
{
    public static string ComputeHmacSha256Hex(string data, string secret)
    {
        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var dataBytes = Encoding.UTF8.GetBytes(data);
        var hash = HMACSHA256.HashData(keyBytes, dataBytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string SignCreatePayment(
        string bookingId,
        long amount,
        long timestamp,
        string secret) =>
        ComputeHmacSha256Hex($"{bookingId}|{amount}|{timestamp}", secret);

    public static string SignWebhook(
        string buildId,
        string bookingId,
        long amount,
        string status,
        long timestamp,
        string secret) =>
        ComputeHmacSha256Hex($"{buildId}|{bookingId}|{amount}|{status}|{timestamp}", secret);

    public static bool VerifyWebhook(
        string buildId,
        string bookingId,
        long amount,
        string status,
        long timestamp,
        string? receivedSignature,
        string secret)
    {
        if (string.IsNullOrWhiteSpace(receivedSignature))
        {
            return false;
        }

        var expected = SignWebhook(buildId, bookingId, amount, status, timestamp, secret);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes = Encoding.UTF8.GetBytes(receivedSignature.Trim().ToLowerInvariant());

        return expectedBytes.Length == actualBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }
}
