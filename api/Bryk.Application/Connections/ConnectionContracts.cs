namespace Bryk.Application.Connections;

/// <summary>One device / platform card on the Connections page.</summary>
public class ConnectionProviderResponse
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>Device · Platform · Recovery · Health.</summary>
    public string Category { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    /// <summary>What the integration brings in: Activities, Sleep, HRV, Weight…</summary>
    public IReadOnlyList<string> DataTypes { get; set; } = Array.Empty<string>();
    /// <summary><c>connected</c>, <c>available</c> (live, not signed in) or <c>coming_soon</c>.</summary>
    public string Status { get; set; } = "coming_soon";
    public string? AccountName { get; set; }
    public DateTime? LastSyncedAtUtc { get; set; }
    public int ImportedActivities { get; set; }
    /// <summary>Set when the provider is live but its status probe failed (expired token, offline).</summary>
    public string? StatusMessage { get; set; }
}

public class ConnectionsResponse
{
    public IReadOnlyList<ConnectionProviderResponse> Providers { get; set; } = Array.Empty<ConnectionProviderResponse>();
}

public class SyncedActivityResponse
{
    public string ExternalId { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Type { get; set; }
    public string? StartTimeLocal { get; set; }
    /// <summary><c>imported</c>, <c>skipped</c> (already in Bryk) or <c>failed</c>.</summary>
    public string Outcome { get; set; } = string.Empty;
    public Guid? WorkoutId { get; set; }
    public bool MatchedPlannedWorkout { get; set; }
    public string? Message { get; set; }
}

public class ConnectionSyncResponse
{
    public string Provider { get; set; } = string.Empty;
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public int Imported { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public IReadOnlyList<SyncedActivityResponse> Activities { get; set; } = Array.Empty<SyncedActivityResponse>();
}

// ---- Garmin bridge port (implemented in Infrastructure; shells out to scripts/garmin/bryk_garmin.py) ----

public record GarminStatus(bool Connected, string? DisplayName, string? Error);

public record GarminFetchedActivity(
    string ActivityId,
    string? Name,
    string? Type,
    string? StartTimeLocal,
    string? FilePath,
    string? Error);

public record GarminFetchResult(DateOnly From, DateOnly To, IReadOnlyList<GarminFetchedActivity> Activities, string? Error);

public interface IGarminBridge
{
    Task DisconnectAsync(CancellationToken ct = default);
    Task<GarminStatus> GetStatusAsync(CancellationToken ct = default);

    /// <summary>Downloads the original .fit of each activity in the last <paramref name="days"/> days into <paramref name="outputDirectory"/>.</summary>
    Task<GarminFetchResult> FetchAsync(int days, string outputDirectory, CancellationToken ct = default);
}

public interface IConnectionsService
{
    Task DisconnectGarminAsync(CancellationToken ct = default);
    Task<ConnectionsResponse> GetAsync(CancellationToken ct = default);

    /// <summary>
    /// Pulls the last <paramref name="days"/> days from Garmin and imports each new activity through the
    /// regular activity-file pipeline (ADR-0010), auto-linking a same-day, same-sport planned session.
    /// Throws <see cref="InvalidOperationException"/> → 409 when Garmin is not connected.
    /// </summary>
    Task<ConnectionSyncResponse> SyncGarminAsync(int days, CancellationToken ct = default);
}
