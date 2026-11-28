using Bryk.Application.Zones;
using Bryk.Domain.Entities;

namespace Bryk.Application.Training.Workouts.Streams;

/// <summary>What the generator needs to know about a workout and its athlete.</summary>
/// <param name="ThresholdPace">Run: s/km; Swim: s/100 m. Null falls back to sensible defaults.</param>
/// <param name="ThresholdHr">Lactate-threshold heart rate (LT2) for the sport.</param>
public sealed record StreamInput(
    Guid WorkoutId,
    Sport Sport,
    int DurationSeconds,
    int? DistanceMeters,
    int? AvgHr,
    int? MaxHr,
    string? Title,
    decimal? Ftp,
    decimal? ThresholdPace,
    decimal? ThresholdHr,
    SportZonesResponse? Zones,
    IReadOnlyList<decimal>? HrBoundaries = null); // the athlete's HR zone boundaries as fractions of threshold HR

/// <summary>
/// Builds a believable second-by-second recording for a workout that only has totals (demo data): the
/// session shape follows its title (intervals, long, easy, strides…), the route is a real loop with real
/// elevation, and the series are scaled so they agree with the stored totals (distance, duration, average
/// and max heart rate). Deterministic per workout id, so the same workout always draws the same.
/// </summary>
public static class WorkoutStreamGenerator
{
    private const int MaxPoints = 600;
    private static readonly int[] PeakDurations = [5, 10, 30, 60, 120, 300, 600, 1200, 1800, 3600, 5400, 7200, 10800];

    private enum Kind { Easy, Long, Intervals, Tempo, Strides, Openers, Brick, Technique, RacePace, Strength }

    public static WorkoutStreamsResponse Generate(StreamInput input)
    {
        var n = Math.Clamp(input.DurationSeconds, 60, 6 * 3600);
        var rng = new Random(Seed(input.WorkoutId));
        var kind = KindOf(input.Sport, input.Title);
        var intensity = Profile(input.Sport, kind, n, rng);
        var moving = input.Sport is Sport.Bike or Sport.Run or Sport.Swim or Sport.Triathlon;

        var route = input.Sport is Sport.Bike or Sport.Run or Sport.Triathlon ? PickRoute(input) : null;

        // Speed and power, second by second.
        var power = input.Sport == Sport.Bike ? new double[n] : null;
        var speed = moving ? new double[n] : null;
        var cadence = input.Sport is Sport.Bike or Sport.Run ? new double[n] : null;
        var ftp = (double)(input.Ftp is > 0 ? input.Ftp.Value : 220m);
        var noise = Noise(n, rng, input.Sport == Sport.Bike ? 0.07 : 0.018, input.Sport == Sport.Bike ? 0.9 : 0.97);

        if (speed is not null)
        {
            var dist = 0.0;
            var v = 0.0;
            for (var t = 0; t < n; t++)
            {
                var grade = route is null ? 0 : Grade(route, dist);
                switch (input.Sport)
                {
                    case Sport.Bike:
                    {
                        var p = intensity[t] * ftp * (1 + noise[t]) * (1 + Math.Clamp(grade * 8, -0.7, 0.6));
                        if (grade < -0.025 && rng.NextDouble() < 0.6) p = 0; // coasting downhill
                        if (intensity[t] <= 0) p = 0;
                        power![t] = Math.Max(0, p);
                        var target = BikeSpeed(power[t], grade, v);
                        v = t == 0 ? target * 0.5 : v + (target - v) * 0.12;
                        cadence![t] = power[t] > 0 ? 86 + 10 * (intensity[t] - 0.7) + noise[t] * 20 : 0;
                        break;
                    }
                    case Sport.Swim:
                    {
                        var thr = 100.0 / (double)(input.ThresholdPace is > 0 ? input.ThresholdPace.Value : 110m);
                        v = intensity[t] <= 0 ? 0 : thr * (0.55 + 0.45 * intensity[t]) * (1 + noise[t]);
                        break;
                    }
                    default:
                    {
                        var thr = 1000.0 / (double)(input.ThresholdPace is > 0 ? input.ThresholdPace.Value : 270m);
                        var target = intensity[t] <= 0 ? 0 : thr * (0.5 + 0.5 * intensity[t]) * (1 - 3 * grade) * (1 + noise[t]);
                        v = t == 0 ? target * 0.6 : v + (target - v) * 0.2;
                        if (cadence is not null) cadence[t] = v <= 0.3 ? 0 : Math.Clamp(164 + 18 * (v / thr - 0.75) + noise[t] * 60, 150, 192);
                        break;
                    }
                }

                speed[t] = Math.Max(0, v);
                dist += speed[t];
            }

            // Agree with the recorded distance.
            var total = speed.Sum();
            if (input.DistanceMeters is > 0 && total > 0)
            {
                var k = input.DistanceMeters.Value / total;
                for (var t = 0; t < n; t++) speed[t] *= k;
            }
        }

        var distance = new double[n];
        for (var t = 1; t < n; t++) distance[t] = distance[t - 1] + (speed?[t - 1] ?? 0);

        var altitude = route is null ? null : new double[n];
        var position = route is null ? null : new double[n][];
        if (route is not null)
        {
            for (var t = 0; t < n; t++)
            {
                var (lat, lng, ele) = route.At(distance[t]);
                altitude![t] = ele;
                position![t] = [lat, lng];
            }
        }

        var hr = HeartRate(input, intensity, n, rng);

        // Downsample for the chart.
        var bucket = Math.Max(1, (int)Math.Ceiling(n / (double)MaxPoints));
        var count = (int)Math.Ceiling(n / (double)bucket);
        var samples = new WorkoutStreamSamples
        {
            IntervalSeconds = bucket,
            Time = Enumerable.Range(0, count).Select(i => i * bucket).ToList(),
            Distance = Enumerable.Range(0, count).Select(i => Math.Round(distance[Math.Min(n - 1, i * bucket)], 1)).ToList(),
            HeartRate = Down(hr, bucket, count).Select(x => (int)Math.Round(x)).ToList(),
            Power = power is null ? null : Down(power, bucket, count).Select(x => (int)Math.Round(x)).ToList(),
            Speed = speed is null ? null : Down(Smooth(speed, 5), bucket, count).Select(x => Math.Round(x, 2)).ToList(),
            Altitude = altitude is null ? null : Down(altitude, bucket, count).Select(x => Math.Round(x, 1)).ToList(),
            Cadence = cadence is null ? null : Down(cadence, bucket, count).Select(x => (int)Math.Round(x)).ToList(),
            Position = position is null
                ? null
                : Enumerable.Range(0, count).Select(i => position[Math.Min(n - 1, i * bucket + bucket / 2)])
                    .Select(p => new[] { Math.Round(p[0], 5), Math.Round(p[1], 5) }).ToList(),
        };

        return new WorkoutStreamsResponse
        {
            WorkoutId = input.WorkoutId,
            Sport = input.Sport,
            IsSimulated = true,
            Route = route is null ? null : RouteTrack(route, distance[^1] + (speed?[^1] ?? 0)),
            Samples = samples,
            Summary = Summarize(input, n, hr, power, speed, altitude, cadence),
            Zones = Zones(input, hr, power, speed),
            Peaks = Peaks(hr, power),
            Splits = speed is null ? null : Splits(input.Sport, distance, hr, power, altitude),
        };
    }

    // ---- Session shape -------------------------------------------------------------------------------

    private static Kind KindOf(Sport sport, string? title)
    {
        if (sport == Sport.Strength) return Kind.Strength;
        var t = (title ?? string.Empty).ToLowerInvariant();
        if (t.Contains("interval")) return Kind.Intervals;
        if (t.Contains("tempo") || t.Contains("threshold")) return Kind.Tempo;
        if (t.Contains("stride")) return Kind.Strides;
        if (t.Contains("opener")) return Kind.Openers;
        if (t.Contains("brick")) return Kind.Brick;
        if (t.Contains("race-pace") || t.Contains("race pace")) return Kind.RacePace;
        if (t.Contains("technique")) return Kind.Technique;
        if (t.Contains("long")) return Kind.Long;
        return Kind.Easy;
    }

    private static double[] Profile(Sport sport, Kind kind, int n, Random rng)
    {
        var x = new double[n];
        var baseline = kind switch
        {
            Kind.Long => 0.70,
            Kind.Tempo => 0.86,
            Kind.Brick => 0.82,
            Kind.Strength => 0.4,
            _ => 0.66,
        };
        Array.Fill(x, baseline);

        var warm = Math.Min(600, (int)(n * 0.12));
        var cool = Math.Min(420, (int)(n * 0.08));
        if (kind is Kind.Brick) warm = cool = Math.Min(60, n / 10);

        switch (kind)
        {
            case Kind.Intervals:
            {
                var work = sport == Sport.Bike ? 300 : sport == Sport.Swim ? 90 : 180;
                var rest = sport == Sport.Bike ? 180 : sport == Sport.Swim ? 30 : 120;
                var main = n - warm - cool;
                var reps = Math.Clamp(main / (work + rest), 2, 8);
                var start = warm + Math.Max(0, (main - reps * (work + rest)) / 2);
                var level = sport == Sport.Bike ? 1.07 : 1.04;
                for (var r = 0; r < reps; r++)
                {
                    var s = start + r * (work + rest);
                    Fill(x, s, work, level + (rng.NextDouble() - 0.5) * 0.04);
                    Fill(x, s + work, rest, 0.5);
                }

                break;
            }
            case Kind.Tempo:
            {
                var main = n - warm - cool;
                Fill(x, warm, main / 2 - 120, 0.88);
                Fill(x, warm + main / 2 - 120, 240, 0.62);
                Fill(x, warm + main / 2 + 120, main / 2 - 120, 0.9);
                break;
            }
            case Kind.Strides:
            {
                var s = n - cool - 6 * 90;
                for (var r = 0; r < 6 && s > warm; r++) Fill(x, s + r * 90, 20, 1.2);
                break;
            }
            case Kind.Openers:
            {
                var s = warm + (n - warm - cool) / 3;
                for (var r = 0; r < 3; r++) Fill(x, s + r * 180, 60, 1.05);
                for (var r = 0; r < 3; r++) Fill(x, s + 600 + r * 120, 12, 1.6);
                break;
            }
            case Kind.Technique:
            case Kind.RacePace:
            {
                // Swim sets: work blocks with short wall rests.
                for (var s = warm; s < n - cool; s += 240)
                {
                    Fill(x, s, 228, kind == Kind.RacePace && (s / 240) % 3 == 2 ? 0.95 : 0.6 + rng.NextDouble() * 0.15);
                    Fill(x, s + 228, 12, 0);
                }

                break;
            }
            case Kind.Strength:
            {
                for (var s = 300; s < n - 180; s += 150)
                {
                    Fill(x, s, 50, 0.75 + rng.NextDouble() * 0.15);
                    Fill(x, s + 50, 100, 0.35);
                }

                break;
            }
        }

        // Warm-up and cool-down ramps (not for strength).
        if (kind != Kind.Strength)
        {
            for (var t = 0; t < warm; t++) x[t] = Math.Min(x[t], 0.5 + (baseline - 0.5) * t / Math.Max(1, warm));
            for (var t = 0; t < cool; t++) x[n - 1 - t] = Math.Min(x[n - 1 - t], 0.5 + (baseline - 0.5) * t / Math.Max(1, cool));
        }

        // Long sessions fade a little late on.
        if (kind == Kind.Long)
        {
            for (var t = n / 2; t < n - cool; t++) x[t] *= 1 - 0.05 * (t - n / 2.0) / n;
        }

        return x;
    }

    private static void Fill(double[] x, int start, int length, double value)
    {
        for (var t = Math.Max(0, start); t < Math.Min(x.Length, start + length); t++) x[t] = value;
    }

    // ---- Physiology ----------------------------------------------------------------------------------

    private static double[] HeartRate(StreamInput input, double[] intensity, int n, Random rng)
    {
        var lthr = (double)(input.ThresholdHr is > 0 ? input.ThresholdHr.Value : input.MaxHr is > 0 ? input.MaxHr.Value * 0.92m : 165m);
        var hr = new double[n];
        var h = lthr * 0.55;
        var wobble = Noise(n, rng, 0.006, 0.98);
        for (var t = 0; t < n; t++)
        {
            var target = lthr * (0.55 + 0.45 * Math.Clamp(intensity[t], 0, 1.25)) + 0.04 * t / 60.0;
            var tau = target > h ? 22.0 : 45.0;
            h += (target - h) / tau;
            hr[t] = h * (1 + wobble[t]);
        }

        // Agree with the recorded average and maximum.
        var mean = hr.Average();
        var max = hr.Max();
        if (input.AvgHr is > 0)
        {
            var avg = input.AvgHr.Value;
            var k = input.MaxHr is > 0 && max > mean ? Math.Clamp((input.MaxHr.Value - avg) / (max - mean), 0.4, 2.5) : 1.0;
            for (var t = 0; t < n; t++) hr[t] = avg + (hr[t] - mean) * k;
        }

        for (var t = 0; t < n; t++) hr[t] = Math.Clamp(hr[t], 55, 205);
        return hr;
    }

    private static double BikeSpeed(double watts, double grade, double current)
    {
        const double mass = 82, g = 9.81, crr = 0.005, rho = 1.2, cda = 0.32;
        if (watts <= 0)
        {
            var slope = crr + grade;
            return slope < 0 ? Math.Min(18, Math.Sqrt(-2 * mass * g * slope / (rho * cda))) : current * 0.9;
        }

        double lo = 0.5, hi = 25;
        for (var i = 0; i < 40; i++)
        {
            var mid = (lo + hi) / 2;
            var need = mid * mass * g * (crr + grade) + 0.5 * rho * cda * mid * mid * mid;
            if (need > watts) hi = mid; else lo = mid;
        }

        return (lo + hi) / 2;
    }

    private static double Grade(DemoRoute route, double dist)
    {
        var a = route.At(dist - 25).Ele;
        var b = route.At(dist + 25).Ele;
        return Math.Clamp((b - a) / 50, -0.12, 0.12);
    }

    // ---- Route ----------------------------------------------------------------------------------------

    private static DemoRoute? PickRoute(StreamInput input)
    {
        var sport = input.Sport == Sport.Triathlon ? Sport.Bike : input.Sport;
        var routes = DemoRoute.For(sport);
        if (routes.Count == 0) return null;
        return routes[(int)((uint)Seed(input.WorkoutId) % (uint)routes.Count)];
    }

    private static WorkoutRoute RouteTrack(DemoRoute route, double meters)
    {
        IEnumerable<double[]> pts;
        if (meters < route.Length)
        {
            pts = route.Points.Where((_, i) => route.Along[i] <= meters).Append(ToArray(route.At(meters)));
        }
        else if (route.IsLoop)
        {
            pts = route.Points;
        }
        else
        {
            // Out and back: the whole way out, then back as far as the distance allows.
            var turn = Math.Max(0, 2 * route.Length - Math.Min(meters, 2 * route.Length));
            pts = route.Points
                .Concat(route.Points.Reverse().Where((_, j) => route.Along[route.Points.Length - 1 - j] >= turn))
                .Append(ToArray(route.At(meters)));
        }
        return new WorkoutRoute
        {
            Name = route.Name,
            Points = pts.Select(p => new[] { Math.Round(p[0], 5), Math.Round(p[1], 5) }).ToList(),
        };

        static double[] ToArray((double Lat, double Lng, double Ele) p) => [p.Lat, p.Lng, p.Ele];
    }

    // ---- Derived views --------------------------------------------------------------------------------

    private static WorkoutStreamSummary Summarize(StreamInput input, int n, double[] hr, double[]? power, double[]? speed, double[]? altitude, double[]? cadence)
    {
        int? gain = null;
        if (altitude is not null)
        {
            var smooth = Smooth(altitude, 30);
            var g = 0.0;
            var anchor = smooth[0];
            foreach (var a in smooth)
            {
                if (a > anchor + 1) { g += a - anchor; anchor = a; }
                else if (a < anchor) anchor = a;
            }

            gain = (int)Math.Round(g);
        }

        var distanceKm = (speed?.Sum() ?? 0) / 1000;
        int calories = input.Sport switch
        {
            Sport.Bike when power is not null => (int)Math.Round(power.Sum() / 1000 * 1.05),
            Sport.Run => (int)Math.Round(distanceKm * 72 * 1.04),
            Sport.Swim => (int)Math.Round(n / 60.0 * 9.5),
            _ => (int)Math.Round(n / 60.0 * 6.5),
        };

        var moving = cadence?.Where(c => c > 0).ToArray();
        return new WorkoutStreamSummary
        {
            MaxHr = (int)Math.Round(hr.Max()),
            AvgPower = power is null ? null : (int)Math.Round(power.Average()),
            NormalizedPower = power is null ? null : NormalizedPower(power),
            MaxPower = power is null ? null : (int)Math.Round(power.Max()),
            AvgSpeed = speed is null ? null : Math.Round(speed.Sum() / n, 2),
            MaxSpeed = speed is null ? null : Math.Round(Smooth(speed, 5).Max(), 2),
            AvgCadence = moving is { Length: > 0 } ? (int)Math.Round(moving.Average()) : null,
            ElevationGain = gain,
            Calories = calories,
        };
    }

    private static int NormalizedPower(double[] power)
    {
        var rolling = Smooth(power, 30);
        return (int)Math.Round(Math.Pow(rolling.Select(p => Math.Pow(p, 4)).Average(), 0.25));
    }

    private static IReadOnlyList<WorkoutZoneSet> Zones(StreamInput input, double[] hr, double[]? power, double[]? speed)
    {
        var sets = new List<WorkoutZoneSet>();

        var lthr = (double)(input.ThresholdHr is > 0 ? input.ThresholdHr.Value : input.MaxHr is > 0 ? input.MaxHr.Value * 0.92m : 165m);
        string[] hrLabels = ["Recovery", "Aerobic", "Tempo", "Threshold", "VO₂ max"];
        double[] hrFrac = input.HrBoundaries is { Count: 4 } hb
            ? [0, .. hb.Select(b => (double)b)]
            : [0, 0.81, 0.90, 0.94, 1.0];
        sets.Add(Bucket(ZoneMetric.Hr, hr, Enumerable.Range(0, 5).Select(i =>
            (i + 1, hrLabels[i], (decimal)Math.Round(lthr * hrFrac[i]), i == 4 ? (decimal?)null : (decimal)Math.Round(lthr * hrFrac[i + 1]))).ToList()));

        var zones = input.Zones;
        if (zones is not null && zones.Metric == ZoneMetric.Power && power is not null)
        {
            sets.Add(PowerZones(zones, power));
        }
        else if (zones is not null && zones.Metric == ZoneMetric.Pace && speed is not null)
        {
            var unit = input.Sport == Sport.Swim ? 100.0 : 1000.0;
            string[] labels = ["Easy", "Aerobic", "Tempo", "Threshold", "Interval"];
            var pace = speed.Select(v => v > 0.3 ? unit / v : double.NaN).ToArray();
            sets.Add(Bucket(ZoneMetric.Pace, pace, zones.Zones.OrderBy(z => z.ZoneNumber)
                .Select(z => (z.ZoneNumber, z.ZoneNumber <= labels.Length ? labels[z.ZoneNumber - 1] : $"Z{z.ZoneNumber}", z.LowerBound, z.UpperBound)).ToList()));
        }

        return sets;
    }

    internal static WorkoutZoneSet PowerZones(SportZonesResponse zones, double[] power)
    {
        string[] labels = ["Active recovery", "Endurance", "Tempo", "Threshold", "VO₂ max", "Anaerobic", "Neuromuscular"];
        return Bucket(ZoneMetric.Power, power, zones.Zones.OrderBy(z => z.ZoneNumber)
            .Select(z => (z.ZoneNumber, z.ZoneNumber <= labels.Length ? labels[z.ZoneNumber - 1] : $"Z{z.ZoneNumber}", z.LowerBound, z.UpperBound)).ToList());
    }

    private static WorkoutZoneSet Bucket(ZoneMetric metric, double[] values, List<(int Zone, string Label, decimal Low, decimal? High)> bands)
    {
        var seconds = new int[bands.Count];
        foreach (var v in values)
        {
            if (double.IsNaN(v)) continue;
            for (var i = 0; i < bands.Count; i++)
            {
                var (_, _, low, high) = bands[i];
                if (v >= (double)low && (high is null || v < (double)high.Value))
                {
                    seconds[i]++;
                    break;
                }
            }
        }

        return new WorkoutZoneSet
        {
            Metric = metric,
            Zones = bands.Select((b, i) => new WorkoutZoneTime { Zone = b.Zone, Label = b.Label, Low = b.Low, High = b.High, Seconds = seconds[i] }).ToList(),
        };
    }

    private static IReadOnlyList<WorkoutPeakCurve> Peaks(double[] hr, double[]? power)
    {
        var curves = new List<WorkoutPeakCurve>();
        if (power is not null) curves.Add(new WorkoutPeakCurve { Metric = ZoneMetric.Power, Points = Best(power) });
        curves.Add(new WorkoutPeakCurve { Metric = ZoneMetric.Hr, Points = Best(hr) });
        return curves;

        static IReadOnlyList<WorkoutPeak> Best(double[] x)
        {
            var prefix = new double[x.Length + 1];
            for (var i = 0; i < x.Length; i++) prefix[i + 1] = prefix[i] + x[i];
            return PeakDurations.Where(d => d <= x.Length).Select(d =>
            {
                var best = 0.0;
                for (var i = d; i <= x.Length; i++) best = Math.Max(best, prefix[i] - prefix[i - d]);
                return new WorkoutPeak { Seconds = d, Value = (int)Math.Round(best / d) };
            }).ToList();
        }
    }

    private static WorkoutSplits? Splits(Sport sport, double[] distance, double[] hr, double[]? power, double[]? altitude)
    {
        var unit = sport switch { Sport.Bike => 5000, Sport.Swim => 100, _ => 1000 };
        if (distance[^1] < unit * 0.5) return null;
        var items = new List<WorkoutSplit>();
        var start = 0;
        for (var t = 1; t < distance.Length; t++)
        {
            var crossed = distance[t] >= (items.Count + 1) * (double)unit;
            var last = t == distance.Length - 1;
            if (!crossed && !last) continue;
            var meters = distance[t] - distance[start];
            if (last && !crossed && meters < unit * 0.2) break;
            items.Add(new WorkoutSplit
            {
                Index = items.Count + 1,
                DistanceMeters = Math.Round(meters),
                Seconds = t - start,
                AvgHr = (int)Math.Round(hr[start..t].Average()),
                AvgPower = power is null ? null : (int)Math.Round(power[start..t].Average()),
                ElevationChange = altitude is null ? 0 : (int)Math.Round(altitude[t] - altitude[start]),
            });
            start = t;
            if (items.Count >= 200) break;
        }

        return new WorkoutSplits { UnitMeters = unit, Items = items };
    }

    // ---- Helpers --------------------------------------------------------------------------------------

    private static int Seed(Guid id)
    {
        var b = id.ToByteArray();
        return BitConverter.ToInt32(b, 0) ^ BitConverter.ToInt32(b, 4) ^ BitConverter.ToInt32(b, 8) ^ BitConverter.ToInt32(b, 12);
    }

    /// <summary>Smoothed (AR(1)) noise with unit-free standard deviation <paramref name="sd"/>.</summary>
    private static double[] Noise(int n, Random rng, double sd, double phi)
    {
        var x = new double[n];
        var scale = sd * Math.Sqrt(1 - phi * phi);
        for (var t = 1; t < n; t++)
        {
            var g = Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
            x[t] = phi * x[t - 1] + scale * g;
        }

        return x;
    }

    private static double[] Smooth(double[] x, int window)
    {
        var y = new double[x.Length];
        var sum = 0.0;
        for (var i = 0; i < x.Length; i++)
        {
            sum += x[i];
            if (i >= window) sum -= x[i - window];
            y[i] = sum / Math.Min(i + 1, window);
        }

        return y;
    }

    private static IEnumerable<double> Down(double[] x, int bucket, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var s = i * bucket;
            var e = Math.Min(x.Length, s + bucket);
            var sum = 0.0;
            for (var j = s; j < e; j++) sum += x[j];
            yield return sum / Math.Max(1, e - s);
        }
    }
}
