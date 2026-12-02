using System.Text.RegularExpressions;
using Bryk.Application.Common;
using Bryk.Domain.Entities;
using Bryk.Domain.Interfaces;

namespace Bryk.Application.Events;

/// <summary>
/// Race-distance readiness for one event: per discipline, the longest single completed session in the
/// last <see cref="RaceReadiness.WindowDays"/> days against the long session most plans build to before
/// that race (the "target"). The target equals the race distance except where plans deliberately stop
/// short: the long-course runs (70.3 → 18 km, Ironman and marathon → 32 km) and the Ironman ride (160 km).
/// </summary>
public sealed class RaceReadinessResponse
{
    public Guid EventId { get; init; }
    public int WindowDays { get; init; }
    public UnitSystem UnitSystem { get; init; }

    /// <summary>Empty when the race distance is unknown (custom distance, or a name we can't read).</summary>
    public IReadOnlyList<RaceReadinessLeg> Legs { get; init; } = [];
}

public sealed class RaceReadinessLeg
{
    public Sport Sport { get; init; }
    public int RaceMeters { get; init; }
    public int TargetMeters { get; init; }

    /// <summary>Null when no session of this sport with a distance falls in the window.</summary>
    public int? LongestMeters { get; init; }
    public DateOnly? LongestDate { get; init; }

    /// <summary>LongestMeters / TargetMeters, 0 when nothing recorded. Not clamped (the UI clamps the bar).</summary>
    public decimal Readiness { get; init; }
}

public static partial class RaceReadiness
{
    public const int WindowDays = 42;

    /// <summary>(sport, race metres, target metres) per discipline, or empty when the distance is unknown.</summary>
    public static IReadOnlyList<(Sport Sport, int Race, int Target)> Legs(Sport? sport, TriathlonDistance? distance, string name, string? customName)
    {
        if (sport == Sport.Triathlon || distance is not null and not TriathlonDistance.Custom)
        {
            return distance switch
            {
                TriathlonDistance.Sprint => [(Sport.Swim, 750, 750), (Sport.Bike, 20_000, 20_000), (Sport.Run, 5_000, 5_000)],
                TriathlonDistance.Olympic => [(Sport.Swim, 1_500, 1_500), (Sport.Bike, 40_000, 40_000), (Sport.Run, 10_000, 10_000)],
                TriathlonDistance.HalfIronman => [(Sport.Swim, 1_900, 1_900), (Sport.Bike, 90_000, 90_000), (Sport.Run, 21_100, 18_000)],
                TriathlonDistance.Ironman => [(Sport.Swim, 3_800, 3_800), (Sport.Bike, 180_200, 160_000), (Sport.Run, 42_200, 32_000)],
                _ => [],
            };
        }

        if (sport == Sport.Run)
        {
            var meters = RunMetersFromName($"{customName} {name}");
            if (meters is null) return [];
            var target = meters > 21_100 ? 32_000 : meters.Value;
            return [(Sport.Run, meters.Value, target)];
        }

        return [];
    }

    /// <summary>Reads a run distance from an event name: "Half Marathon", "Marathon", "10K", "5 km", "10 mile".</summary>
    public static int? RunMetersFromName(string text)
    {
        var t = text.ToLowerInvariant();
        if (t.Contains("half marathon") || t.Contains("half-marathon")) return 21_100;
        if (t.Contains("marathon")) return 42_200;
        var km = KmRegex().Match(t);
        if (km.Success) return (int)Math.Round(decimal.Parse(km.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) * 1000);
        var mi = MileRegex().Match(t);
        if (mi.Success) return (int)Math.Round(decimal.Parse(mi.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) * 1609.344m);
        return null;
    }

    public static IReadOnlyList<RaceReadinessLeg> Compute(IReadOnlyList<(Sport Sport, int Race, int Target)> legs, IEnumerable<Workout> recent)
    {
        var list = recent.ToList();
        return legs.Select(l =>
        {
            var best = list
                .Where(w => w.Sport == l.Sport && w.ActualDistanceMeters is > 0)
                .OrderByDescending(w => w.ActualDistanceMeters)
                .ThenByDescending(w => w.CompletedDate)
                .FirstOrDefault();
            var longest = best?.ActualDistanceMeters;
            return new RaceReadinessLeg
            {
                Sport = l.Sport,
                RaceMeters = l.Race,
                TargetMeters = l.Target,
                LongestMeters = longest,
                LongestDate = best?.CompletedDate,
                Readiness = longest is { } v && l.Target > 0 ? Math.Round((decimal)v / l.Target, 3) : 0m,
            };
        }).ToList();
    }

    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*(?:k|km)\b")]
    private static partial Regex KmRegex();

    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*(?:mi|mile|miler|miles)\b")]
    private static partial Regex MileRegex();
}

public interface IRaceReadinessService
{
    /// <summary>Readiness for one of the current athlete's events. Throws KeyNotFoundException if not theirs.</summary>
    Task<RaceReadinessResponse> GetAsync(Guid eventId, CancellationToken ct = default);
}

public class RaceReadinessService(
    ICurrentUserService currentUser,
    IEventRepository eventRepo,
    IWorkoutRepository workoutRepo,
    IAthleteRepository athleteRepo,
    TimeProvider? clock = null) : IRaceReadinessService
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<RaceReadinessResponse> GetAsync(Guid eventId, CancellationToken ct = default)
    {
        var athleteId = currentUser.GetCurrentAthleteId();
        var ev = await eventRepo.GetByIdAsync(eventId, ct);
        if (ev is null || ev.AthleteId != athleteId) throw new KeyNotFoundException();

        var athlete = await athleteRepo.GetByIdAsync(athleteId, ct);
        var legs = RaceReadiness.Legs(ev.Sport, ev.TriathlonDistance, ev.Name, ev.CustomDistanceName);
        IReadOnlyList<RaceReadinessLeg> result = [];
        if (legs.Count > 0)
        {
            var today = DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
            var recent = await workoutRepo.GetByAthleteInRangeAsync(athleteId, today.AddDays(-(RaceReadiness.WindowDays - 1)), today, ct);
            result = RaceReadiness.Compute(legs, recent);
        }

        return new RaceReadinessResponse
        {
            EventId = ev.Id,
            WindowDays = RaceReadiness.WindowDays,
            UnitSystem = athlete?.UnitSystem ?? UnitSystem.Metric,
            Legs = result,
        };
    }
}
