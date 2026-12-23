using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;

namespace EventGO.Tests;

/// <summary>
/// Giả lập endpoint OAuth của Google và Facebook. Mỗi <c>code</c> đăng ký trước
/// ứng với một người dùng; code lạ thì trả lỗi như nhà cung cấp thật.
/// </summary>
public sealed class FakeExternalProviderHandler : HttpMessageHandler
{
    public const string GoogleClientId = "google-client-id.apps.googleusercontent.com";
    public const string GoogleSecret = "google-client-secret-value";
    public const string FacebookAppId = "1234567890";
    public const string FacebookSecret = "facebook-app-secret-value";

    private readonly ConcurrentDictionary<string, GoogleUser> _google = new();
    private readonly ConcurrentDictionary<string, FacebookUser> _facebook = new();

    public ConcurrentQueue<(HttpMethod Method, Uri Uri, string Body)> Requests { get; } = new();

    public void AddGoogle(string code, string sub, string? email, bool emailVerified = true, string? name = "Google User") =>
        _google[code] = new GoogleUser(sub, email, emailVerified, name);

    public void AddFacebook(string code, string id, string? email, string? name = "Facebook User") =>
        _facebook[code] = new FacebookUser(id, email, name);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken);
        var uri = request.RequestUri!;
        Requests.Enqueue((request.Method, uri, body));

        if (uri.Host == "oauth2.googleapis.com" && uri.AbsolutePath == "/token" && request.Method == HttpMethod.Post)
        {
            var form = HttpUtility.ParseQueryString(body);
            if (form["client_id"] != GoogleClientId
                || form["client_secret"] != GoogleSecret
                || form["grant_type"] != "authorization_code"
                || form["redirect_uri"] != "https://eventgo.test/auth/callback/google"
                || form["code"] is not { } code
                || !_google.ContainsKey(code))
            {
                return Json(HttpStatusCode.BadRequest, new { error = "invalid_grant" });
            }

            return Json(HttpStatusCode.OK, new { access_token = "g-at-" + code, token_type = "Bearer", id_token = "unused" });
        }

        if (uri.Host == "openidconnect.googleapis.com" && uri.AbsolutePath == "/v1/userinfo")
        {
            var token = request.Headers.Authorization?.Parameter ?? string.Empty;
            if (request.Headers.Authorization?.Scheme != "Bearer"
                || !token.StartsWith("g-at-", StringComparison.Ordinal)
                || !_google.TryGetValue(token["g-at-".Length..], out var user))
            {
                return Json(HttpStatusCode.Unauthorized, new { error = "invalid_token" });
            }

            return Json(HttpStatusCode.OK, new { sub = user.Sub, email = user.Email, email_verified = user.EmailVerified, name = user.Name });
        }

        if (uri.Host == "graph.facebook.com" && uri.AbsolutePath == "/v23.0/oauth/access_token")
        {
            var query = HttpUtility.ParseQueryString(uri.Query);
            if (query["client_id"] != FacebookAppId
                || query["client_secret"] != FacebookSecret
                || query["redirect_uri"] != "https://eventgo.test/auth/callback/facebook"
                || query["code"] is not { } code
                || !_facebook.ContainsKey(code))
            {
                return Json(HttpStatusCode.BadRequest, new { error = new { message = "Invalid verification code format.", type = "OAuthException" } });
            }

            return Json(HttpStatusCode.OK, new { access_token = "fb-at-" + code, token_type = "bearer", expires_in = 5183944 });
        }

        if (uri.Host == "graph.facebook.com" && uri.AbsolutePath == "/v23.0/me")
        {
            var query = HttpUtility.ParseQueryString(uri.Query);
            var token = query["access_token"] ?? string.Empty;
            if (!token.StartsWith("fb-at-", StringComparison.Ordinal)
                || !_facebook.TryGetValue(token["fb-at-".Length..], out var user)
                || query["appsecret_proof"] != AppSecretProof(token))
            {
                return Json(HttpStatusCode.BadRequest, new { error = new { message = "Invalid OAuth access token.", type = "OAuthException" } });
            }

            object payload = user.Email is null
                ? new { id = user.Id, name = user.Name }
                : new { id = user.Id, name = user.Name, email = user.Email };
            return Json(HttpStatusCode.OK, payload);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    public static string AppSecretProof(string accessToken)
    {
        using var hmac = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes(FacebookSecret));
        return Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes(accessToken)));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object payload) =>
        new(status)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

    private sealed record GoogleUser(string Sub, string? Email, bool EmailVerified, string? Name);

    private sealed record FacebookUser(string Id, string? Email, string? Name);
}
