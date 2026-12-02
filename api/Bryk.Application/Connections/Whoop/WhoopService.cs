using System.Collections.Concurrent;
using Bryk.Application.Common;

namespace Bryk.Application.Connections.Whoop;

/// <summary>
/// WHOOP connection lifecycle: consent redirect, callback, token refresh, data pull and disconnect.
/// Tokens are refreshed shortly before expiry and once more if WHOOP answers 401. Refreshes are serialized
/// per athlete because WHOOP rotates refresh tokens: of two concurrent refreshes only the first succeeds,
/// and the loser would otherwise strand the connection.
/// </summary>
public class WhoopService(
    ICurrentUserService currentUser,
    IWhoopClient client,
    IWhoopTokenStore tokenStore,
    IWhoopAuthStateStore stateStore,
    TimeProvider? clock = null) : IWhoopService
{
    public const int MinDays = 1;
    public const int MaxDays = 30;

    /// <summary>Refresh when the access token has less than this left, so a pull never starts on a dying token.</summary>
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(2);

    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> RefreshLocks = new();
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public string GetAuthorizeUrl()
    {
        EnsureConfigured();
        var state = stateStore.Issue(currentUser.GetCurrentAthleteId());
        return client.BuildAuthorizeUrl(state);
    }

    public async Task<WhoopCallbackResult> CompleteAuthorizationAsync(string? code, string? state, string? error, CancellationToken ct = default)
    {
        // Consume the state first, even on a WHOOP-side error, so it can never be replayed.
        var athleteId = string.IsNullOrEmpty(state) ? null : stateStore.Consume(state);

        if (!string.IsNullOrEmpty(error))
        {
            return new WhoopCallbackResult(false, error);
        }
        if (athleteId is null)
        {
            return new WhoopCallbackResult(false, "invalid_state");
        }
        if (string.IsNullOrEmpty(code))
        {
            return new WhoopCallbackResult(false, "missing_code");
        }

        try
        {
            var tokens = await client.ExchangeCodeAsync(code, ct);
            await tokenStore.SaveAsync(athleteId.Value, tokens, ct);
            return new WhoopCallbackResult(true, null);
        }
        catch (WhoopApiException)
        {
            return new WhoopCallbackResult(false, "token_exchange_failed");
        }
    }

    public async Task<WhoopStatusResponse> GetStatusAsync(CancellationToken ct = default)
    {
        var athleteId = currentUser.GetCurrentAthleteId();
        var response = new WhoopStatusResponse { Configured = client.IsConfigured };

        var stored = await tokenStore.GetAsync(athleteId, ct);
        if (stored is null)
        {
            return response;
        }

        response.Connected = true;
        try
        {
            var profile = await CallAsync(athleteId, (token, c) => client.GetProfileAsync(token, c), ct);
            response.AccountName = $"{profile.FirstName} {profile.LastName}".Trim();
        }
        catch (WhoopApiException ex)
        {
            response.StatusMessage = ex.Message;
        }

        var current = await tokenStore.GetAsync(athleteId, ct);
        response.Scope = current?.Scope;
        response.AccessTokenExpiresAtUtc = current?.ExpiresAtUtc;
        return response;
    }

    public async Task<WhoopDataResponse> GetDataAsync(int days, CancellationToken ct = default)
    {
        days = Math.Clamp(days, MinDays, MaxDays);
        var athleteId = currentUser.GetCurrentAthleteId();
        if (await tokenStore.GetAsync(athleteId, ct) is null)
        {
            throw new InvalidOperationException("WHOOP is not connected.");
        }

        var to = _clock.GetUtcNow();
        var from = to.AddDays(-days);

        // Sequential on purpose: WHOOP allows 100 requests a minute per app.
        return new WhoopDataResponse
        {
            From = from,
            To = to,
            Profile = await CallAsync(athleteId, (t, c) => client.GetProfileAsync(t, c), ct),
            Body = await CallAsync(athleteId, (t, c) => client.GetBodyMeasurementAsync(t, c), ct),
            Cycles = await CallAsync(athleteId, (t, c) => client.GetCyclesAsync(t, from, to, c), ct),
            Recoveries = await CallAsync(athleteId, (t, c) => client.GetRecoveriesAsync(t, from, to, c), ct),
            Sleeps = await CallAsync(athleteId, (t, c) => client.GetSleepsAsync(t, from, to, c), ct),
            Workouts = await CallAsync(athleteId, (t, c) => client.GetWorkoutsAsync(t, from, to, c), ct),
        };
    }

    public async Task<IReadOnlyList<WhoopImportedDay>> GetDailyReadingsAsync(CancellationToken ct = default)
    {
        var athlete = currentUser.GetCurrentAthleteId();
        var end = _clock.GetUtcNow();
        // Include the overnight cycle leading into the first local calendar day.
        var start = end.AddDays(-32);
        return WhoopMapper.BuildDays(new WhoopDataResponse
        {
            Cycles = await CallAsync(athlete, (token, c) => client.GetCyclesAsync(token, start, end, c), ct),
            Sleeps = await CallAsync(athlete, (token, c) => client.GetSleepsAsync(token, start, end, c), ct),
            Recoveries = await CallAsync(athlete, (token, c) => client.GetRecoveriesAsync(token, start, end, c), ct)
        });
    }

    public Task<IReadOnlyList<WhoopSleep>> GetSleepsAsync(CancellationToken ct = default)
    {
        var end = _clock.GetUtcNow();
        return CallAsync(currentUser.GetCurrentAthleteId(),
            (token, cancellation) => client.GetSleepsAsync(token, end.AddDays(-30), end, cancellation), ct);
    }

    public async Task DisconnectAsync(CancellationToken ct = default)
    {
        var athleteId = currentUser.GetCurrentAthleteId();
        var stored = await tokenStore.GetAsync(athleteId, ct);
        if (stored is null)
        {
            return;
        }

        try
        {
            await CallAsync(athleteId, async (t, c) => { await client.RevokeAsync(t, c); return true; }, ct);
        }
        catch (WhoopApiException)
        {
            // Best effort: the user can also remove the app in WHOOP. Local tokens go either way.
        }
        await tokenStore.DeleteAsync(athleteId, ct);
    }

    /// <summary>Runs a WHOOP call with a fresh token; on 401 refreshes once and retries.</summary>
    private async Task<T> CallAsync<T>(Guid athleteId, Func<string, CancellationToken, Task<T>> call, CancellationToken ct)
    {
        var tokens = await GetValidTokensAsync(athleteId, forceRefresh: false, ct);
        try
        {
            return await call(tokens.AccessToken, ct);
        }
        catch (WhoopApiException ex) when (ex.StatusCode == 401)
        {
            tokens = await GetValidTokensAsync(athleteId, forceRefresh: true, ct, rejectedAccessToken: tokens.AccessToken);
            return await call(tokens.AccessToken, ct);
        }
    }

    private async Task<WhoopTokens> GetValidTokensAsync(Guid athleteId, bool forceRefresh, CancellationToken ct, string? rejectedAccessToken = null)
    {
        var tokens = await tokenStore.GetAsync(athleteId, ct)
            ?? throw new InvalidOperationException("WHOOP is not connected.");
        if (!forceRefresh && !IsExpiring(tokens))
        {
            return tokens;
        }

        var gate = RefreshLocks.GetOrAdd(athleteId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            // Another request may have refreshed while this one waited: re-read and reuse its result.
            tokens = await tokenStore.GetAsync(athleteId, ct)
                ?? throw new InvalidOperationException("WHOOP is not connected.");
            var alreadyRefreshed = forceRefresh
                ? tokens.AccessToken != rejectedAccessToken
                : !IsExpiring(tokens);
            if (alreadyRefreshed)
            {
                return tokens;
            }

            var refreshed = await client.RefreshAsync(tokens.RefreshToken, ct);
            await tokenStore.SaveAsync(athleteId, refreshed, ct);
            return refreshed;
        }
        finally
        {
            gate.Release();
        }
    }

    private bool IsExpiring(WhoopTokens tokens) => tokens.ExpiresAtUtc - _clock.GetUtcNow() < RefreshMargin;

    private void EnsureConfigured()
    {
        if (!client.IsConfigured)
        {
            throw new InvalidOperationException("WHOOP is not configured: set Whoop:ClientId, Whoop:ClientSecret and Whoop:RedirectUri.");
        }
    }
}
