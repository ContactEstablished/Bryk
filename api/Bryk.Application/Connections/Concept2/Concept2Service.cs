using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Bryk.Application.Common;
using Bryk.Application.Training.Load;
using Bryk.Domain.Entities;
using Bryk.Domain.Interfaces;

namespace Bryk.Application.Connections.Concept2;

public sealed class Concept2Service(ICurrentUserService currentUser, IConcept2Client client, IConcept2TokenStore store,
    IWorkoutRepository workouts, ILoadService load, IUnitOfWork unit)
{
    // The demo has one application instance. Serialize token rotation, sync and disconnect for each athlete.
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Gates = new();
    private Guid Athlete => currentUser.GetCurrentAthleteId();
    private SemaphoreSlim Gate => Gates.GetOrAdd(Athlete, _ => new SemaphoreSlim(1, 1));

    public async Task<Concept2Status> StatusAsync(CancellationToken ct) =>
        new(client.Configured, client.Configured && await store.ReadAsync(Athlete, client.Host, ct) is not null);

    public async Task ConnectAsync(string code, CancellationToken ct)
    {
        var gate = Gate;
        await gate.WaitAsync(ct);
        try
        {
            var tokens = await client.ExchangeAsync(code, ct);
            await store.WriteAsync(Athlete, client.Host, tokens, CancellationToken.None);
        }
        finally { gate.Release(); }
    }

    public async Task DisconnectAsync(CancellationToken ct)
    {
        if (!client.Configured) return;
        var gate = Gate;
        await gate.WaitAsync(ct);
        try { store.Delete(Athlete, client.Host); }
        finally { gate.Release(); }
    }

    public async Task<ConnectionSyncResponse> SyncAsync(DateOnly today, CancellationToken ct)
    {
        var gate = Gate;
        await gate.WaitAsync(ct);
        try
        {
            var from = today.AddDays(-6);
            var results = await ReadResultsAsync(from, today, ct);

            var outcomes = new List<SyncedActivityResponse>();
            var seen = new HashSet<Guid>();
            foreach (var result in results)
            {
                var activity = new SyncedActivityResponse { ExternalId = result.Id.ToString(CultureInfo.InvariantCulture), Type = result.Type };
                outcomes.Add(activity);
                var workout = Map(Athlete, client.Host, result);
                if (workout is null || workout.CompletedDate < from || workout.CompletedDate > today)
                {
                    activity.Outcome = "failed";
                    activity.Message = "Unsupported or incomplete result";
                    continue;
                }
                activity.WorkoutId = workout.Id;
                activity.Name = workout.Notes;
                if (!seen.Add(workout.Id) || await workouts.GetByIdAsync(workout.Id, ct) is not null)
                {
                    activity.Outcome = "skipped";
                    activity.Message = "Already in Bryk";
                    continue;
                }
                workout.ComputedLoad = await load.ComputeActualLoadAsync(workout, ct);
                await workouts.AddAsync(workout, ct);
                activity.Outcome = "imported";
                activity.Message = "Imported";
            }
            await unit.SaveChangesAsync(ct);
            return new ConnectionSyncResponse
            {
                Provider = "concept2", From = from, To = today, Activities = outcomes,
                Imported = outcomes.Count(a => a.Outcome == "imported"), Skipped = outcomes.Count(a => a.Outcome == "skipped"),
                Failed = outcomes.Count(a => a.Outcome == "failed")
            };
        }
        finally { gate.Release(); }
    }

    public async Task<IReadOnlyList<Concept2Session>> SessionsAsync(DateOnly today, CancellationToken ct, int days = 30)
    {
        var gate = Gate;
        await gate.WaitAsync(ct);
        try
        {
            var from = DateOnly.FromDayNumber(Math.Max(0, today.DayNumber - days + 1));
            var results = await ReadResultsAsync(from, today, ct);
            return results.DistinctBy(r => (r.UserId, r.Id))
                .Select(r => (Result: r, Workout: Map(Athlete, client.Host, r)))
                .Where(x => x.Workout is not null && x.Workout.CompletedDate >= from && x.Workout.CompletedDate <= today)
                .OrderByDescending(x => x.Result.Date, StringComparer.Ordinal)
                .Select(x => new Concept2Session(x.Workout!.Id, x.Workout.CompletedDate, x.Workout.Sport.ToString(),
                    x.Workout.ActualDurationSeconds, x.Workout.ActualDistanceMeters, x.Workout.AvgHr, x.Result.Id, x.Result.Date, x.Result.StrokeRate)).ToList();
        }
        finally { gate.Release(); }
    }

    public Task<Concept2Timeline> TimelineAsync(long resultId, CancellationToken ct) =>
        ReadLockedAsync(token => client.TimelineAsync(token, resultId, ct), ct);

    public Task<byte[]> ExportAsync(long resultId, string format, CancellationToken ct) =>
        ReadLockedAsync(token => client.ExportAsync(token, resultId, format, ct), ct);

    private async Task<T> ReadLockedAsync<T>(Func<string, Task<T>> read, CancellationToken ct)
    {
        var gate = Gate;
        await gate.WaitAsync(ct);
        try { return await ReadAuthorizedAsync(read, ct); }
        finally { gate.Release(); }
    }

    private Task<IReadOnlyList<Concept2Result>> ReadResultsAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
        ReadAuthorizedAsync(token => client.ResultsAsync(token, from, to, ct), ct);

    private async Task<T> ReadAuthorizedAsync<T>(Func<string, Task<T>> read, CancellationToken ct)
    {
        if (!client.Configured) throw new InvalidOperationException("Concept2 is not configured.");
        var tokens = await store.ReadAsync(Athlete, client.Host, ct) ??
            throw new InvalidOperationException("Connect your Concept2 Logbook first.");
        if (tokens.ExpiresAt <= DateTimeOffset.UtcNow.AddMinutes(2)) tokens = await RefreshAsync(tokens, ct);
        try { return await read(tokens.AccessToken); }
        catch (Concept2ApiException ex) when (ex.Status == 401)
        {
            tokens = await RefreshAsync(tokens, ct);
            return await read(tokens.AccessToken);
        }
    }

    private async Task<Concept2Tokens> RefreshAsync(Concept2Tokens tokens, CancellationToken ct)
    {
        var fresh = await client.RefreshAsync(tokens.RefreshToken, ct);
        await store.WriteAsync(Athlete, client.Host, fresh, CancellationToken.None);
        return fresh;
    }

    public static Workout? Map(Guid athlete, string host, Concept2Result result)
    {
        Sport? sport = result.Type switch
        {
            "rower" or "dynamic" or "slides" => Sport.Rowing,
            "skierg" => Sport.SkiErg,
            "bike" => Sport.Bike,
            _ => null
        };
        if (sport is null || result.UserId <= 0 || result.Id <= 0 || result.Time is not > 0 ||
            !DateTime.TryParseExact(result.Date, ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var local)) return null;
        var identity = FormattableString.Invariant($"concept2/{host}/{athlete:N}/{result.UserId}/{result.Id}");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        return new Workout
        {
            Id = new Guid(hash.AsSpan(0, 16)), AthleteId = athlete, Sport = sport.Value, CompletedDate = DateOnly.FromDateTime(local),
            ActualDurationSeconds = (int)Math.Round(result.Time.Value / 10m, MidpointRounding.AwayFromZero),
            ActualDistanceMeters = result.Distance is >= 0 ? result.Distance : null,
            AvgHr = result.HeartRate?.Average is > 0 ? result.HeartRate.Average : null,
            MaxHr = result.HeartRate?.Max is > 0 ? result.HeartRate.Max : null,
            Notes = sport == Sport.Bike ? "Concept2 BikeErg" : $"Concept2 {sport}"
        };
    }
}
