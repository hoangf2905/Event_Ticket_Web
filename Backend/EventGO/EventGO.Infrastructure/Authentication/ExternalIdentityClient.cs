using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventGO.Infrastructure.Authentication;

/// <summary>Người dùng nhà cung cấp trả về sau khi đổi code.</summary>
public sealed record ExternalIdentity(
    string Provider,
    string ProviderKey,
    string? Email,
    bool EmailVerified,
    string? Name);

/// <summary>
/// Đổi authorization code lấy thông tin người dùng, gọi thẳng HTTP tới Google/Facebook.
/// <c>redirect_uri</c> luôn lấy từ cấu hình. Không ghi log code hay token.
/// </summary>
public sealed class ExternalIdentityClient(
    HttpClient http,
    IOptions<ExternalLoginOptions> options,
    ILogger<ExternalIdentityClient> logger)
{
    private const string GoogleTokenUrl = "https://oauth2.googleapis.com/token";
    private const string GoogleUserInfoUrl = "https://openidconnect.googleapis.com/v1/userinfo";

    private readonly ExternalLoginOptions _options = options.Value;

    public static string GoogleAuthorizationUrl(ExternalLoginOptions options) =>
        "https://accounts.google.com/o/oauth2/v2/auth"
        + $"?client_id={Uri.EscapeDataString(options.Google.ClientId!)}"
        + $"&redirect_uri={Uri.EscapeDataString(options.RedirectUriFor(ExternalLoginOptions.GoogleProvider))}"
        + "&response_type=code"
        + $"&scope={Uri.EscapeDataString("openid email profile")}"
        + "&prompt=select_account";

    public static string FacebookAuthorizationUrl(ExternalLoginOptions options) =>
        $"https://www.facebook.com/{options.Facebook.GraphApiVersion}/dialog/oauth"
        + $"?client_id={Uri.EscapeDataString(options.Facebook.AppId!)}"
        + $"&redirect_uri={Uri.EscapeDataString(options.RedirectUriFor(ExternalLoginOptions.FacebookProvider))}"
        + "&response_type=code"
        + "&scope=email";

    public async Task<ExternalIdentity?> ExchangeAsync(
        string provider,
        string code,
        CancellationToken cancellationToken)
    {
        try
        {
            return provider switch
            {
                ExternalLoginOptions.GoogleProvider => await ExchangeGoogleAsync(code, cancellationToken),
                ExternalLoginOptions.FacebookProvider => await ExchangeFacebookAsync(code, cancellationToken),
                _ => null
            };
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException or InvalidOperationException
            || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(
                "External login exchange with {Provider} failed: {ErrorType}",
                provider,
                exception.GetType().Name);
            return null;
        }
    }

    private async Task<ExternalIdentity?> ExchangeGoogleAsync(string code, CancellationToken cancellationToken)
    {
        using var tokenResponse = await http.PostAsync(
            GoogleTokenUrl,
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["code"] = code,
                ["client_id"] = _options.Google.ClientId!,
                ["client_secret"] = _options.Google.ClientSecret!,
                ["redirect_uri"] = _options.RedirectUriFor(ExternalLoginOptions.GoogleProvider),
                ["grant_type"] = "authorization_code"
            }),
            cancellationToken);
        var accessToken = await ReadAccessTokenAsync(tokenResponse, ExternalLoginOptions.GoogleProvider, cancellationToken);
        if (accessToken is null)
        {
            return null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, GoogleUserInfoUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var userResponse = await http.SendAsync(request, cancellationToken);
        if (!userResponse.IsSuccessStatusCode)
        {
            LogStatus(ExternalLoginOptions.GoogleProvider, "userinfo", userResponse);
            return null;
        }

        using var user = await ReadJsonAsync(userResponse, cancellationToken);
        var root = user.RootElement;
        var sub = GetString(root, "sub");
        if (string.IsNullOrWhiteSpace(sub))
        {
            return null;
        }

        // Google trả email_verified dạng bool; một số tài liệu cũ ghi dạng chuỗi.
        var verified = root.TryGetProperty("email_verified", out var flag)
            && (flag.ValueKind == JsonValueKind.True
                || (flag.ValueKind == JsonValueKind.String && flag.GetString() == "true"));

        return new ExternalIdentity(
            ExternalLoginOptions.GoogleProvider,
            sub,
            GetString(root, "email"),
            verified,
            GetString(root, "name"));
    }

    private async Task<ExternalIdentity?> ExchangeFacebookAsync(string code, CancellationToken cancellationToken)
    {
        var graph = $"https://graph.facebook.com/{_options.Facebook.GraphApiVersion}";
        var tokenUrl = $"{graph}/oauth/access_token"
            + $"?client_id={Uri.EscapeDataString(_options.Facebook.AppId!)}"
            + $"&redirect_uri={Uri.EscapeDataString(_options.RedirectUriFor(ExternalLoginOptions.FacebookProvider))}"
            + $"&client_secret={Uri.EscapeDataString(_options.Facebook.AppSecret!)}"
            + $"&code={Uri.EscapeDataString(code)}";
        using var tokenResponse = await http.GetAsync(tokenUrl, cancellationToken);
        var accessToken = await ReadAccessTokenAsync(tokenResponse, ExternalLoginOptions.FacebookProvider, cancellationToken);
        if (accessToken is null)
        {
            return null;
        }

        var meUrl = $"{graph}/me"
            + $"?fields={Uri.EscapeDataString("id,name,email")}"
            + $"&access_token={Uri.EscapeDataString(accessToken)}"
            + $"&appsecret_proof={AppSecretProof(accessToken, _options.Facebook.AppSecret!)}";
        using var userResponse = await http.GetAsync(meUrl, cancellationToken);
        if (!userResponse.IsSuccessStatusCode)
        {
            LogStatus(ExternalLoginOptions.FacebookProvider, "me", userResponse);
            return null;
        }

        using var user = await ReadJsonAsync(userResponse, cancellationToken);
        var root = user.RootElement;
        var id = GetString(root, "id");
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var email = GetString(root, "email");
        // Facebook chỉ trả email chính đã xác nhận; không có thì người dùng đăng ký bằng SĐT.
        return new ExternalIdentity(
            ExternalLoginOptions.FacebookProvider,
            id,
            email,
            !string.IsNullOrWhiteSpace(email),
            GetString(root, "name"));
    }

    private async Task<string?> ReadAccessTokenAsync(
        HttpResponseMessage response,
        string provider,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            LogStatus(provider, "token", response);
            return null;
        }

        using var json = await ReadJsonAsync(response, cancellationToken);
        var token = GetString(json.RootElement, "access_token");
        return string.IsNullOrWhiteSpace(token) ? null : token;
    }

    private void LogStatus(string provider, string step, HttpResponseMessage response) =>
        logger.LogWarning(
            "External login {Provider} {Step} request returned {StatusCode}",
            provider,
            step,
            (int)response.StatusCode);

    private static async Task<JsonDocument> ReadJsonAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private static string? GetString(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string AppSecretProof(string accessToken, string appSecret)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), Encoding.UTF8.GetBytes(accessToken));
        return Convert.ToHexStringLower(hash);
    }
}
