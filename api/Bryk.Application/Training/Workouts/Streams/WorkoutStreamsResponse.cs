using Bryk.Domain.Entities;

namespace Bryk.Application.Training.Workouts.Streams;

/// <summary>
/// A completed workout's time series and the views derived from it (zones, peaks, splits), shaped for the
/// workout detail page. Arrays in <see cref="Samples"/> are parallel and evenly spaced by
/// <see cref="WorkoutStreamSamples.IntervalSeconds"/>; a channel the sport doesn't record is null.
/// </summary>
public sealed class WorkoutStreamsResponse
{
    public Guid WorkoutId { get; init; }
    public Sport Sport { get; init; }

    /// <summary>True when the series is generated from the workout's totals (demo data), not recorded.</summary>
    public bool IsSimulated { get; init; }

    public WorkoutRoute? Route { get; init; }
    public WorkoutStreamSamples Samples { get; init; } = new();
    public WorkoutStreamSummary Summary { get; init; } = new();
    public IReadOnlyList<WorkoutZoneSet> Zones { get; init; } = [];
    public IReadOnlyList<WorkoutPeakCurve> Peaks { get; init; } = [];
    public WorkoutSplits? Splits { get; init; }
}

/// <summary>The GPS track drawn on the map: [lat, lng] pairs, start to finish.</summary>
public sealed class WorkoutRoute
{
    public string Name { get; init; } = string.Empty;
    public IReadOnlyList<double[]> Points { get; init; } = [];
}

public sealed class WorkoutStreamSamples
{
    public int IntervalSeconds { get; init; }
    public IReadOnlyList<int> Time { get; init; } = [];
    public IReadOnlyList<double> Distance { get; init; } = [];
    public IReadOnlyList<int>? HeartRate { get; init; }
    public IReadOnlyList<int>? Power { get; init; }

    /// <summary>Metres per second.</summary>
    public IReadOnlyList<double>? Speed { get; init; }

    public IReadOnlyList<double>? Altitude { get; init; }
    public IReadOnlyList<int>? Cadence { get; init; }

    /// <summary>[lat, lng] at each sample, for the map marker that follows the chart cursor.</summary>
    public IReadOnlyList<double[]>? Position { get; init; }
}

public sealed class WorkoutStreamSummary
{
    public int? MaxHr { get; init; }
    public int? AvgPower { get; init; }
    public int? NormalizedPower { get; init; }
    public int? MaxPower { get; init; }
    public double? AvgSpeed { get; init; }
    public double? MaxSpeed { get; init; }
    public int? AvgCadence { get; init; }
    public int? ElevationGain { get; init; }
    public int? Calories { get; init; }
}

/// <summary>Time in each zone for one metric (Hr, Power or Pace). Bounds are bpm, watts or s/km.</summary>
public sealed class WorkoutZoneSet
{
    public ZoneMetric Metric { get; init; }
    public IReadOnlyList<WorkoutZoneTime> Zones { get; init; } = [];
}

public sealed class WorkoutZoneTime
{
    public int Zone { get; init; }
    public string Label { get; init; } = string.Empty;
    public decimal Low { get; init; }
    public decimal? High { get; init; }
    public int Seconds { get; init; }
}

/// <summary>Best average over each duration: power (W) or heart rate (bpm).</summary>
public sealed class WorkoutPeakCurve
{
    public ZoneMetric Metric { get; init; }
    public IReadOnlyList<WorkoutPeak> Points { get; init; } = [];
}

public sealed class WorkoutPeak
{
    public int Seconds { get; init; }
    public int Value { get; init; }
}

public sealed class WorkoutSplits
{
    /// <summary>Split length in metres: 1000 (run), 5000 (bike) or 100 (swim).</summary>
    public int UnitMeters { get; init; }

    public IReadOnlyList<WorkoutSplit> Items { get; init; } = [];
}

public sealed class WorkoutSplit
{
    public int Index { get; init; }
    public double DistanceMeters { get; init; }
    public int Seconds { get; init; }
    public int? AvgHr { get; init; }
    public int? AvgPower { get; init; }
    public int ElevationChange { get; init; }
}
