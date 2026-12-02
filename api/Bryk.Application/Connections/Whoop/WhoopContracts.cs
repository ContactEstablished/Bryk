namespace Bryk.Application.Connections.Whoop;

// ---- WHOOP API v2 shapes (https://developer.whoop.com/api). Property names map 1:1 to WHOOP's snake_case
// fields through the client's naming policy, so renaming a property here breaks deserialization. Every
// score field is nullable: WHOOP only sends `score` when `score_state` is SCORED. ----

public record WhoopProfile(long UserId, string? Email, string? FirstName, string? LastName);

public record WhoopBodyMeasurement(decimal? HeightMeter, decimal? WeightKilogram, int? MaxHeartRate);

public record WhoopCycleScore(decimal? Strain, decimal? Kilojoule, int? AverageHeartRate, int? MaxHeartRate);

/// <summary>One physiological day. <see cref="End"/> is null for the cycle in progress.</summary>
public record WhoopCycle(
    long Id,
    DateTimeOffset Start,
    DateTimeOffset? End,
    string? TimezoneOffset,
    string? ScoreState,
    WhoopCycleScore? Score,
    int? StepCount);

public record WhoopRecoveryScore(
    bool? UserCalibrating,
    decimal? RecoveryScore,
    decimal? RestingHeartRate,
    decimal? HrvRmssdMilli,
    decimal? Spo2Percentage,
    decimal? SkinTempCelsius);

/// <summary>Recovery has no id of its own; it is keyed by its cycle and the sleep that produced it.</summary>
public record WhoopRecovery(
    long CycleId,
    Guid SleepId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? ScoreState,
    WhoopRecoveryScore? Score);

public record WhoopSleepStageSummary(
    long? TotalInBedTimeMilli,
    long? TotalAwakeTimeMilli,
    long? TotalNoDataTimeMilli,
    long? TotalLightSleepTimeMilli,
    long? TotalSlowWaveSleepTimeMilli,
    long? TotalRemSleepTimeMilli,
    int? SleepCycleCount,
    int? DisturbanceCount);

public record WhoopSleepScore(
    WhoopSleepStageSummary? StageSummary,
    decimal? RespiratoryRate,
    decimal? SleepPerformancePercentage,
    decimal? SleepConsistencyPercentage,
    decimal? SleepEfficiencyPercentage);

/// <summary>A sleep or a nap (<see cref="Nap"/>); both come from the same collection.</summary>
public record WhoopSleep(
    Guid Id,
    long CycleId,
    DateTimeOffset Start,
    DateTimeOffset End,
    string? TimezoneOffset,
    bool Nap,
    string? ScoreState,
    WhoopSleepScore? Score);

public record WhoopZoneDurations(
    long? ZoneZeroMilli,
    long? ZoneOneMilli,
    long? ZoneTwoMilli,
    long? ZoneThreeMilli,
    long? ZoneFourMilli,
    long? ZoneFiveMilli);

public record WhoopWorkoutScore(
    decimal? Strain,
    int? AverageHeartRate,
    int? MaxHeartRate,
    decimal? Kilojoule,
    decimal? PercentRecorded,
    decimal? DistanceMeter,
    decimal? AltitudeGainMeter,
    decimal? AltitudeChangeMeter,
    WhoopZoneDurations? ZoneDurations);

/// <summary>Use <see cref="SportName"/>; WHOOP's numeric sport_id is deprecated.</summary>
public record WhoopWorkout(
    Guid Id,
    DateTimeOffset Start,
    DateTimeOffset End,
    string? TimezoneOffset,
    string? SportName,
    string? ScoreState,
    WhoopWorkoutScore? Score);

// ---- OAuth tokens ----

/// <summary>
/// One athlete's WHOOP OAuth tokens. WHOOP rotates refresh tokens: every refresh returns a new pair and
/// invalidates the old one, so the new pair must be saved before anything else uses it.
/// </summary>
public record WhoopTokens(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAtUtc, string? Scope);

/// <summary>A WHOOP call failed (HTTP error, rate limit, bad payload). Maps to 502.</summary>
public class WhoopApiException(string message, int? statusCode = null, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>WHOOP's HTTP status, when there was one (401 = token rejected, 429 = rate limited).</summary>
    public int? StatusCode { get; } = statusCode;
}

// ---- Ports (implemented in Infrastructure) ----

/// <summary>WHOOP OAuth 2.0 and v2 REST client. Stateless: every data call takes the access token.</summary>
public interface IWhoopClient
{
    /// <summary>True when <c>Whoop:ClientId</c>, <c>Whoop:ClientSecret</c> and <c>Whoop:RedirectUri</c> are all set.</summary>
    bool IsConfigured { get; }

    string BuildAuthorizeUrl(string state);
    Task<WhoopTokens> ExchangeCodeAsync(string code, CancellationToken ct = default);
    Task<WhoopTokens> RefreshAsync(string refreshToken, CancellationToken ct = default);

    /// <summary>Revokes this app's access for the user at WHOOP (also stops webhooks).</summary>
    Task RevokeAsync(string accessToken, CancellationToken ct = default);

    Task<WhoopProfile> GetProfileAsync(string accessToken, CancellationToken ct = default);
    Task<WhoopBodyMeasurement> GetBodyMeasurementAsync(string accessToken, CancellationToken ct = default);

    // Collections: every page is followed, so the result is the whole [start, end) window.
    Task<IReadOnlyList<WhoopCycle>> GetCyclesAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default);
    Task<IReadOnlyList<WhoopRecovery>> GetRecoveriesAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default);
    Task<IReadOnlyList<WhoopSleep>> GetSleepsAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default);
    Task<IReadOnlyList<WhoopWorkout>> GetWorkoutsAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default);
}

/// <summary>Per-athlete token persistence. Implementations must keep tokens encrypted at rest.</summary>
public interface IWhoopTokenStore
{
    Task<WhoopTokens?> GetAsync(Guid athleteId, CancellationToken ct = default);
    Task SaveAsync(Guid athleteId, WhoopTokens tokens, CancellationToken ct = default);
    Task DeleteAsync(Guid athleteId, CancellationToken ct = default);
}

/// <summary>
/// Short-lived, single-use OAuth <c>state</c> values. The state carries the athlete across the redirect,
/// so the callback never trusts "whoever is signed in now" and rejects forged or replayed callbacks.
/// </summary>
public interface IWhoopAuthStateStore
{
    string Issue(Guid athleteId);

    /// <summary>Returns the athlete the state was issued for and removes it; null when unknown or expired.</summary>
    Guid? Consume(string state);
}

/// <summary>Symmetric encryption for secrets stored outside the database (implemented in the API host).</summary>
public interface ISecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedText);
}

// ---- Service ----

public record WhoopCallbackResult(bool Connected, string? Error);

public class WhoopStatusResponse
{
    /// <summary>True when the API has a client id, secret and redirect URI.</summary>
    public bool Configured { get; set; }
    public bool Connected { get; set; }
    public string? AccountName { get; set; }
    public string? Scope { get; set; }
    public DateTimeOffset? AccessTokenExpiresAtUtc { get; set; }
    /// <summary>Set when tokens exist but WHOOP rejected them or was unreachable.</summary>
    public string? StatusMessage { get; set; }
}

/// <summary>Everything WHOOP holds for the athlete over a window. Read-only preview; nothing is saved.</summary>
public class WhoopDataResponse
{
    public DateTimeOffset From { get; set; }
    public DateTimeOffset To { get; set; }
    public WhoopProfile? Profile { get; set; }
    public WhoopBodyMeasurement? Body { get; set; }
    public IReadOnlyList<WhoopCycle> Cycles { get; set; } = Array.Empty<WhoopCycle>();
    public IReadOnlyList<WhoopRecovery> Recoveries { get; set; } = Array.Empty<WhoopRecovery>();
    public IReadOnlyList<WhoopSleep> Sleeps { get; set; } = Array.Empty<WhoopSleep>();
    public IReadOnlyList<WhoopWorkout> Workouts { get; set; } = Array.Empty<WhoopWorkout>();
}

public interface IWhoopService
{
    /// <summary>The WHOOP consent URL for the current athlete. Throws <see cref="InvalidOperationException"/> (409) when unconfigured.</summary>
    string GetAuthorizeUrl();

    /// <summary>Handles WHOOP's redirect. Never throws for user-facing failures; returns them as <see cref="WhoopCallbackResult.Error"/>.</summary>
    Task<WhoopCallbackResult> CompleteAuthorizationAsync(string? code, string? state, string? error, CancellationToken ct = default);

    Task<WhoopStatusResponse> GetStatusAsync(CancellationToken ct = default);

    /// <summary>Pulls the last <paramref name="days"/> (1–30) days. Throws <see cref="InvalidOperationException"/> (409) when not connected.</summary>
    Task<WhoopDataResponse> GetDataAsync(int days, CancellationToken ct = default);

    Task<IReadOnlyList<WhoopSleep>> GetSleepsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<WhoopImportedDay>> GetDailyReadingsAsync(CancellationToken ct = default);

    /// <summary>Revokes access at WHOOP (best effort) and always deletes the stored tokens.</summary>
    Task DisconnectAsync(CancellationToken ct = default);
}
