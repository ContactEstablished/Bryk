using Bryk.Application.Common;
using Bryk.Application.Zones;
using Bryk.Domain.Entities;
using Bryk.Domain.Interfaces;

namespace Bryk.Application.Training.Workouts.Streams;

public interface IWorkoutStreamService
{
    /// <summary>The workout's time series, zones, peaks and splits. Throws KeyNotFoundException if not the athlete's.</summary>
    Task<WorkoutStreamsResponse> GetAsync(Guid workoutId, CancellationToken ct = default);

    /// <summary>
    /// Seconds per heart-rate zone across one sport's completed workouts in the last <paramref name="days"/>
    /// days, bucketed sample by sample against the athlete's own HR zones (the Zones page donut).
    /// </summary>
    Task<HrTimeInZoneResponse> GetHrTimeInZoneAsync(Sport sport, int days, CancellationToken ct = default);
}

public sealed class HrTimeInZoneResponse
{
    public Sport Sport { get; init; }
    public int Days { get; init; }
    public int Workouts { get; init; }
    public int TotalSeconds { get; init; }
    public IReadOnlyList<HrZoneSeconds> Zones { get; init; } = [];
}

public sealed class HrZoneSeconds
{
    public int Zone { get; init; }
    public int Seconds { get; init; }
}

/// <summary>
/// Serves workout streams. Workouts in the demo carry totals only, so the series are generated from those
/// totals (see <see cref="WorkoutStreamGenerator"/>) and flagged <see cref="WorkoutStreamsResponse.IsSimulated"/>.
/// </summary>
public class WorkoutStreamService(
    ICurrentUserService currentUser,
    IWorkoutRepository workoutRepo,
    ITrainingPlanRepository planRepo,
    IAthleteRepository athleteRepo,
    IZoneService zoneService,
    TimeProvider? clock = null) : IWorkoutStreamService
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<WorkoutStreamsResponse> GetAsync(Guid workoutId, CancellationToken ct = default)
    {
        var athleteId = currentUser.GetCurrentAthleteId();
        var workout = await workoutRepo.GetByIdAsync(workoutId, ct);
        if (workout is null || workout.AthleteId != athleteId) throw new KeyNotFoundException();

        string? title = null;
        if (workout.PlannedWorkoutId is { } pid)
        {
            title = (await planRepo.GetPlannedWorkoutWithStructureAsync(pid, ct))?.Title;
        }

        var ctx = await LoadContextAsync(athleteId, ct);
        return WorkoutStreamGenerator.Generate(ctx.Input(workout, title));
    }

    public async Task<HrTimeInZoneResponse> GetHrTimeInZoneAsync(Sport sport, int days, CancellationToken ct = default)
    {
        days = Math.Clamp(days, 7, 365);
        var athleteId = currentUser.GetCurrentAthleteId();
        var today = DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
        var workouts = (await workoutRepo.GetByAthleteInRangeAsync(athleteId, today.AddDays(-(days - 1)), today, ct))
            .Where(w => w.Sport == sport && (w.ActualDurationSeconds ?? 0) > 0)
            .ToList();

        var ctx = await LoadContextAsync(athleteId, ct);
        var seconds = new int[5];
        foreach (var w in workouts)
        {
            // Titles only change the session's shape; the stored totals (avg HR, duration) drive the HR.
            string? title = null;
            if (w.PlannedWorkoutId is { } pid)
            {
                title = (await planRepo.GetPlannedWorkoutWithStructureAsync(pid, ct))?.Title;
            }

            var hr = WorkoutStreamGenerator.Generate(ctx.Input(w, title)).Zones.FirstOrDefault(z => z.Metric == ZoneMetric.Hr);
            foreach (var z in hr?.Zones ?? [])
            {
                if (z.Zone is >= 1 and <= 5) seconds[z.Zone - 1] += z.Seconds;
            }
        }

        return new HrTimeInZoneResponse
        {
            Sport = sport,
            Days = days,
            Workouts = workouts.Count,
            TotalSeconds = seconds.Sum(),
            Zones = seconds.Select((s, i) => new HrZoneSeconds { Zone = i + 1, Seconds = s }).ToList(),
        };
    }

    private async Task<StreamContext> LoadContextAsync(Guid athleteId, CancellationToken ct)
    {
        var athlete = await athleteRepo.GetWithSportProfilesAsync(athleteId, ct);
        var zones = await zoneService.GetZonesAsync(ct);
        var settings = await zoneService.GetSettingsAsync(ct);
        return new StreamContext(athlete?.SportProfiles.ToList() ?? [], zones, settings);
    }

    private sealed record StreamContext(List<AthleteSportProfile> Profiles, ZonesResponse Zones, ZoneSettingsResponse Settings)
    {
        private AthleteSportProfile? Profile(Sport s) => Profiles.FirstOrDefault(p => p.Sport == s && p.IsActive);

        public StreamInput Input(Workout workout, string? title)
        {
            var own = Profile(workout.Sport);
            var hrSet = Settings.Sports.FirstOrDefault(s => s.Sport == workout.Sport)?.Sets.FirstOrDefault(s => s.Metric == ZoneMetric.Hr);
            return new StreamInput(
                workout.Id,
                workout.Sport,
                workout.ActualDurationSeconds ?? 3600,
                workout.ActualDistanceMeters,
                workout.AvgHr,
                workout.MaxHr,
                title,
                Profile(Sport.Bike)?.ThresholdValue,
                workout.Sport is Sport.Run or Sport.Swim ? own?.ThresholdValue : null,
                own?.Lt2 ?? Profile(Sport.Run)?.Lt2,
                Zones.Sports.FirstOrDefault(z => z.Sport == workout.Sport),
                hrSet?.Boundaries);
        }
    }
}
