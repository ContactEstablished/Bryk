using Bryk.Domain.Entities;

namespace Bryk.Application.Zones;

/// <summary>
/// The zone sets each sport carries and their default boundaries, as fractions of threshold. Every set
/// is expressed so a higher fraction is a harder effort: power and heart rate directly, pace as speed
/// relative to threshold (threshold pace / pace). A set with N zones has N-1 boundaries; Z1 starts at 0
/// and the top zone is open-ended.
///
///   Swim: CSS pace (5) + threshold HR (5)
///   Bike: FTP power (7, Coggan) + threshold HR (5)
///   Run:  threshold pace (5) + critical power (5, optional) + threshold HR (5)
/// </summary>
public static class ZoneModel
{
    public sealed record SetDefinition(
        ZoneMetric Metric,
        decimal[] DefaultBoundaries,
        decimal AxisMin,
        decimal AxisMax,
        decimal ThresholdMin,
        decimal ThresholdMax,
        bool Optional = false)
    {
        public int ZoneCount => DefaultBoundaries.Length + 1;
    }

    // Pace boundaries are the old pace multiples (1.25 / 1.15 / 1.05 / 1.00 × threshold pace) as speed.
    private static readonly decimal[] PaceDefaults = { 1m / 1.25m, 1m / 1.15m, 1m / 1.05m, 1.00m };
    private static readonly decimal[] HrDefaults = { 0.85m, 0.90m, 0.95m, 1.00m };

    private static readonly Dictionary<Sport, SetDefinition[]> Sets = new()
    {
        [Sport.Swim] = new[]
        {
            new SetDefinition(ZoneMetric.Pace, PaceDefaults, 0.70m, 1.12m, 70m, 150m),
            new SetDefinition(ZoneMetric.Hr, HrDefaults, 0.65m, 1.12m, 120m, 200m),
        },
        [Sport.Bike] = new[]
        {
            new SetDefinition(ZoneMetric.Power, new[] { 0.55m, 0.75m, 0.90m, 1.05m, 1.20m, 1.50m }, 0.30m, 1.80m, 100m, 450m),
            new SetDefinition(ZoneMetric.Hr, new[] { 0.81m, 0.90m, 0.94m, 1.00m }, 0.65m, 1.12m, 120m, 200m),
        },
        [Sport.Run] = new[]
        {
            new SetDefinition(ZoneMetric.Pace, PaceDefaults, 0.70m, 1.12m, 180m, 420m),
            new SetDefinition(ZoneMetric.Power, new[] { 0.80m, 0.90m, 1.00m, 1.15m }, 0.55m, 1.35m, 150m, 450m, Optional: true),
            new SetDefinition(ZoneMetric.Hr, HrDefaults, 0.65m, 1.12m, 120m, 200m),
        },
    };

    public static IReadOnlyList<Sport> ZoneSports { get; } = new[] { Sport.Swim, Sport.Bike, Sport.Run };

    public static IReadOnlyList<SetDefinition> For(Sport sport) =>
        Sets.TryGetValue(sport, out var s) ? s : Array.Empty<SetDefinition>();

    public static SetDefinition? Find(Sport sport, ZoneMetric metric) => For(sport).FirstOrDefault(d => d.Metric == metric);

    /// <summary>The sport's primary set (the first one): what GET /zones and the rest of the app use.</summary>
    public static ZoneMetric PrimaryMetric(Sport sport) => For(sport).FirstOrDefault()?.Metric
        ?? throw new Exceptions.ValidationException(new[] { $"Zones are not defined for {sport}." });

    /// <summary>The threshold a set's fractions multiply, read from the sport profile.</summary>
    public static decimal? Threshold(AthleteSportProfile? profile, ZoneMetric metric, Sport sport) => profile is null
        ? null
        : metric switch
        {
            ZoneMetric.Hr => profile.Lt2,
            ZoneMetric.Power when sport == Sport.Run => profile.CriticalPower,
            _ => profile.ThresholdValue,
        };

    /// <summary>Boundaries -> per-zone (lower, upper) fractions; Z1 starts at 0 and the top is open.</summary>
    public static IEnumerable<(int Zone, decimal Low, decimal? High)> Bands(IReadOnlyList<decimal> boundaries)
    {
        for (var i = 0; i <= boundaries.Count; i++)
        {
            yield return (i + 1, i == 0 ? 0m : boundaries[i - 1], i < boundaries.Count ? boundaries[i] : null);
        }
    }

    /// <summary>
    /// A fraction band in a metric's own units. Power/HR multiply; pace divides (seconds per unit, so a
    /// faster zone is a smaller number) and is returned numerically ordered Low &lt;= High: the fastest
    /// zone bottoms out at 0 and the slowest is open-ended.
    /// </summary>
    public static (decimal Low, decimal? High) ToAbsolute(ZoneMetric metric, decimal threshold, decimal lowPct, decimal? highPct)
    {
        if (metric != ZoneMetric.Pace)
        {
            return (Math.Round(threshold * lowPct, 2), highPct is { } h ? Math.Round(threshold * h, 2) : null);
        }

        var low = highPct is { } hp && hp > 0 ? Math.Round(threshold / hp, 2) : 0m;
        decimal? high = lowPct > 0 ? Math.Round(threshold / lowPct, 2) : null;
        return (low, high);
    }

    /// <summary>The inverse of <see cref="ToAbsolute"/>.</summary>
    public static (decimal LowPct, decimal? HighPct) ToFraction(ZoneMetric metric, decimal threshold, decimal low, decimal? high)
    {
        if (metric != ZoneMetric.Pace)
        {
            return (Math.Round(low / threshold, 6), high is { } h ? Math.Round(h / threshold, 6) : null);
        }

        var lowPct = high is { } hi && hi > 0 ? Math.Round(threshold / hi, 6) : 0m;
        decimal? highPct = low > 0 ? Math.Round(threshold / low, 6) : null;
        return (lowPct, highPct);
    }
}
