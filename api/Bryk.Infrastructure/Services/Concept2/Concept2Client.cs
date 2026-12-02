using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bryk.Application.Connections.Concept2;
using Microsoft.Extensions.Configuration;

namespace Bryk.Infrastructure.Services.Concept2;

public sealed class Concept2Client(HttpClient http, IConfiguration config) : IConcept2Client
{
    private const string Scope = "results:read";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public string Host => config["Concept2:Host"] ?? "";
    private string? RedirectUri => config["Concept2:RedirectUri"];
    public bool Configured => Host is "log-dev.concept2.com" or "log.concept2.com"
        && !string.IsNullOrWhiteSpace(config["Concept2:ClientId"])
        && !string.IsNullOrWhiteSpace(config["Concept2:ClientSecret"])
        && Uri.TryCreate(RedirectUri, UriKind.Absolute, out var uri)
        && (uri.Scheme == "https" || (uri.IsLoopback && uri.Scheme == "http"));

    public string AuthorizeUrl(string state)
    {
        EnsureConfigured();
        return $"https://{Host}/oauth/authorize?response_type=code&scope={Uri.EscapeDataString(Scope)}" +
            $"&client_id={Uri.EscapeDataString(config["Concept2:ClientId"]!)}&redirect_uri={Uri.EscapeDataString(RedirectUri!)}&state={Uri.EscapeDataString(state)}";
    }

    public Task<Concept2Tokens> ExchangeAsync(string code, CancellationToken ct) =>
        TokenAsync(new() { ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = RedirectUri! }, ct);

    public Task<Concept2Tokens> RefreshAsync(string refreshToken, CancellationToken ct) =>
        TokenAsync(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken }, ct);

    private async Task<Concept2Tokens> TokenAsync(Dictionary<string, string> fields, CancellationToken ct)
    {
        EnsureConfigured();
        fields["client_id"] = config["Concept2:ClientId"]!;
        fields["client_secret"] = config["Concept2:ClientSecret"]!;
        fields["scope"] = Scope;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{Host}/oauth/access_token")
            { Content = new FormUrlEncodedContent(fields) };
        var pair = await SendAsync<TokenResponse>(request, ct);
        if (string.IsNullOrWhiteSpace(pair.AccessToken) || string.IsNullOrWhiteSpace(pair.RefreshToken) || pair.ExpiresIn <= 0)
            throw new Concept2ApiException();
        return new(pair.AccessToken, pair.RefreshToken, DateTimeOffset.UtcNow.AddSeconds(pair.ExpiresIn));
    }

    public async Task<IReadOnlyList<Concept2Result>> ResultsAsync(string token, DateOnly from, DateOnly to, CancellationToken ct)
    {
        EnsureConfigured();
        var all = new List<Concept2Result>();
        for (var page = 1; ; page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"https://{Host}/api/users/me/results?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&number=250&page={page}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.ParseAdd("application/vnd.c2logbook.v1+json");
            var result = await SendAsync<ResultPage>(request, ct);
            all.AddRange(result.Data ?? throw new Concept2ApiException());
            if (result.Meta?.Pagination is not { } pagination || page >= pagination.TotalPages) return all;
            if (pagination.CurrentPage != page || result.Data.Length == 0) throw new Concept2ApiException();
        }
    }

    public async Task<Concept2Timeline> TimelineAsync(string token, long resultId, CancellationToken ct)
    {
        EnsureConfigured();
        var url = $"https://{Host}/api/users/me/results/{resultId}";
        async Task<T> Get<T>(string address)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.ParseAdd("application/vnd.c2logbook.v1+json");
            return await SendAsync<T>(request, ct);
        }
        var detail = (await Get<ResultDetailResponse>(url)).Data;
        if (detail.ValueKind != JsonValueKind.Object) throw new Concept2ApiException();
        var summary = detail.Deserialize<Concept2Summary>(Json);
        var workout = detail.TryGetProperty("workout", out var breakdown) && breakdown.ValueKind == JsonValueKind.Object
            ? breakdown.Deserialize<WorkoutBreakdown>(Json) : null;
        Concept2Stroke[] strokes = [];
        try
        {
            var readings = (await Get<StrokeResponse>(url + "/strokes")).Data;
            if (readings?.Any(s => s.T >= 0 && (s.P > 0 || s.Spm > 0 || s.Hr > 0 || s.D > 0)) == true)
                strokes = readings;
        }
        catch (Concept2ApiException ex) when (ex.Status == 404) { /* Logbook has no stroke data. */ }
        var isInterval = workout?.Intervals is { Length: > 0 };
        return new(strokes, isInterval ? workout!.Intervals! : workout?.Splits ?? [], summary, workout?.Targets, isInterval);
    }

    public async Task<byte[]> ExportAsync(string token, long resultId, string format, CancellationToken ct)
    {
        EnsureConfigured();
        if (format is not ("csv" or "fit" or "tcx")) throw new ArgumentOutOfRangeException(nameof(format));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://{Host}/api/users/me/results/{resultId}/export/{format}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) throw new Concept2ApiException((int)response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    private sealed record StrokeResponse(Concept2Stroke[]? Data);
    private sealed record ResultDetailResponse(JsonElement Data);
    private sealed record WorkoutBreakdown(Concept2Split[]? Intervals, Concept2Split[]? Splits, Concept2Targets? Targets);

    private async Task<T> SendAsync<T>(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw new Concept2ApiException((int)response.StatusCode);
            return await response.Content.ReadFromJsonAsync<T>(Json, ct) ?? throw new Concept2ApiException();
        }
        catch (HttpRequestException) { throw new Concept2ApiException(); }
        catch (JsonException) { throw new Concept2ApiException(); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new Concept2ApiException(); }
    }

    private void EnsureConfigured()
    {
        if (!Configured) throw new InvalidOperationException("Concept2 is not configured.");
    }

    private sealed record TokenResponse(string AccessToken, string RefreshToken, int ExpiresIn);
    private sealed record ResultPage(Concept2Result[]? Data, Metadata? Meta);
    private sealed record Metadata(Pagination? Pagination);
    private sealed record Pagination(int CurrentPage, int TotalPages);
}
