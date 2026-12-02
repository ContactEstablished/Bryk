using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Bryk.Application.Connections.Whoop;
using Microsoft.Extensions.Configuration;

namespace Bryk.Infrastructure.Services.Whoop;

/// <summary>
/// WHOOP OAuth 2.0 + v2 REST client (https://developer.whoop.com). Config: <c>Whoop:ClientId</c> and
/// <c>Whoop:ClientSecret</c> (user-secrets in development) and <c>Whoop:RedirectUri</c>, which must match a
/// redirect URL registered on the app in the WHOOP Developer Dashboard. Client credentials go in the
/// form body, as WHOOP's docs do. Nothing here logs or echoes a token or secret.
/// </summary>
public class WhoopClient(HttpClient http, IConfiguration config) : IWhoopClient
{
    public const string AuthorizeEndpoint = "https://api.prod.whoop.com/oauth/oauth2/auth";
    public const string TokenEndpoint = "https://api.prod.whoop.com/oauth/oauth2/token";
    public const string ApiBase = "https://api.prod.whoop.com/developer";

    /// <summary><c>offline</c> is what makes WHOOP return a refresh token.</summary>
    public const string Scopes = "offline read:profile read:body_measurement read:cycles read:recovery read:sleep read:workout";

    /// <summary>WHOOP's maximum page size.</summary>
    public const int PageLimit = 25;

    /// <summary>Runaway guard: 200 pages × 25 records is far beyond any window the service asks for.</summary>
    public const int MaxPages = 200;

    private const int ErrorBodyPreviewLength = 300;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private string? ClientId => config["Whoop:ClientId"];
    private string? ClientSecret => config["Whoop:ClientSecret"];
    private string? RedirectUri => config["Whoop:RedirectUri"];

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret) && !string.IsNullOrWhiteSpace(RedirectUri);

    public string BuildAuthorizeUrl(string state)
    {
        EnsureConfigured();
        return AuthorizeEndpoint
            + "?response_type=code"
            + "&client_id=" + Uri.EscapeDataString(ClientId!)
            + "&redirect_uri=" + Uri.EscapeDataString(RedirectUri!)
            + "&scope=" + Uri.EscapeDataString(Scopes)
            + "&state=" + Uri.EscapeDataString(state);
    }

    public Task<WhoopTokens> ExchangeCodeAsync(string code, CancellationToken ct = default)
    {
        EnsureConfigured();
        return RequestTokensAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = RedirectUri!,
            ["client_id"] = ClientId!,
            ["client_secret"] = ClientSecret!,
        }, ct);
    }

    public Task<WhoopTokens> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        EnsureConfigured();
        return RequestTokensAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = ClientId!,
            ["client_secret"] = ClientSecret!,
            ["scope"] = "offline",
        }, ct);
    }

    public async Task RevokeAsync(string accessToken, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{ApiBase}/v2/user/access");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await SendAsync(request, ct);
        await EnsureSuccessAsync(response, "revoke access", ct);
    }

    public Task<WhoopProfile> GetProfileAsync(string accessToken, CancellationToken ct = default) =>
        GetAsync<WhoopProfile>(accessToken, $"{ApiBase}/v2/user/profile/basic", ct);

    public Task<WhoopBodyMeasurement> GetBodyMeasurementAsync(string accessToken, CancellationToken ct = default) =>
        GetAsync<WhoopBodyMeasurement>(accessToken, $"{ApiBase}/v2/user/measurement/body", ct);

    public Task<IReadOnlyList<WhoopCycle>> GetCyclesAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default) =>
        GetAllPagesAsync<WhoopCycle>(accessToken, "v2/cycle", start, end, ct);

    public Task<IReadOnlyList<WhoopRecovery>> GetRecoveriesAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default) =>
        GetAllPagesAsync<WhoopRecovery>(accessToken, "v2/recovery", start, end, ct);

    public Task<IReadOnlyList<WhoopSleep>> GetSleepsAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default) =>
        GetAllPagesAsync<WhoopSleep>(accessToken, "v2/activity/sleep", start, end, ct);

    public Task<IReadOnlyList<WhoopWorkout>> GetWorkoutsAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default) =>
        GetAllPagesAsync<WhoopWorkout>(accessToken, "v2/activity/workout", start, end, ct);

    private async Task<IReadOnlyList<T>> GetAllPagesAsync<T>(string accessToken, string path, DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        var results = new List<T>();
        string? nextToken = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var url = $"{ApiBase}/{path}?limit={PageLimit}&start={Uri.EscapeDataString(FormatInstant(start))}&end={Uri.EscapeDataString(FormatInstant(end))}";
            if (!string.IsNullOrEmpty(nextToken))
            {
                url += "&nextToken=" + Uri.EscapeDataString(nextToken);
            }

            var body = await GetAsync<WhoopPage<T>>(accessToken, url, ct);
            if (body.Records is { } records)
            {
                results.AddRange(records);
            }

            nextToken = body.NextToken;
            if (string.IsNullOrEmpty(nextToken))
            {
                return results;
            }
        }

        throw new WhoopApiException($"WHOOP returned more than {MaxPages} pages for {path}; stopped to avoid a runaway pull.");
    }

    private async Task<T> GetAsync<T>(string accessToken, string url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await SendAsync(request, ct);
        await EnsureSuccessAsync(response, "read data", ct);
        return await ReadJsonAsync<T>(response, ct);
    }

    private async Task<WhoopTokens> RequestTokensAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenEndpoint) { Content = new FormUrlEncodedContent(form) };
        using var response = await SendAsync(request, ct);
        await EnsureSuccessAsync(response, "issue tokens", ct);

        var token = await ReadJsonAsync<TokenResponse>(response, ct);
        if (string.IsNullOrEmpty(token.AccessToken))
        {
            throw new WhoopApiException("WHOOP's token response had no access token.");
        }
        if (string.IsNullOrEmpty(token.RefreshToken))
        {
            throw new WhoopApiException("WHOOP returned no refresh token. Check that the app requests the 'offline' scope.");
        }

        return new WhoopTokens(token.AccessToken, token.RefreshToken, DateTimeOffset.UtcNow.AddSeconds(token.ExpiresIn), token.Scope);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new WhoopApiException("WHOOP could not be reached.", null, ex);
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string action, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var status = (int)response.StatusCode;
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var reset = response.Headers.TryGetValues("X-RateLimit-Reset", out var values) ? values.FirstOrDefault() : null;
            var wait = reset is null ? "" : $" Try again in {reset} seconds.";
            throw new WhoopApiException($"WHOOP rate limit reached.{wait}", status);
        }
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new WhoopApiException("WHOOP rejected the access token. Reconnect WHOOP.", status);
        }

        // WHOOP's error bodies are OAuth error codes or validation text; never the request, so no secrets.
        var body = await response.Content.ReadAsStringAsync(ct);
        var preview = body.Length > ErrorBodyPreviewLength ? body[..ErrorBodyPreviewLength] : body;
        throw new WhoopApiException($"WHOOP could not {action} (HTTP {status}). {preview}".Trim(), status);
    }

    private static async Task<T> ReadJsonAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(Json, ct)
                ?? throw new WhoopApiException("WHOOP returned an empty response.");
        }
        catch (JsonException ex)
        {
            throw new WhoopApiException($"WHOOP returned data Bryk could not read ({typeof(T).Name}).", null, ex);
        }
    }

    private static string FormatInstant(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private void EnsureConfigured()
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("WHOOP is not configured: set Whoop:ClientId, Whoop:ClientSecret and Whoop:RedirectUri.");
        }
    }

    private sealed record WhoopPage<T>(List<T>? Records, string? NextToken);

    private sealed record TokenResponse(string? AccessToken, string? RefreshToken, int ExpiresIn, string? Scope, string? TokenType);
}
