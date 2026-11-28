using System.Text.Json;
using Bryk.Domain.Entities;

namespace Bryk.Application.Training.Workouts.Streams;

/// <summary>
/// A small library of real routes (OpenStreetMap routing, with elevation) used to place simulated workouts
/// on a map. Points are [lat, lng, elevation m]; the list is loaded once from the embedded DemoRoutes.json.
/// </summary>
public sealed class DemoRoute
{
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public Sport Sport { get; init; }
    public double[][] Points { get; init; } = [];

    /// <summary>Cumulative distance (m) at each point.</summary>
    public double[] Along { get; init; } = [];

    public double Length => Along.Length == 0 ? 0 : Along[^1];

    /// <summary>True when the route ends where it starts; otherwise longer efforts ride it out and back.</summary>
    public bool IsLoop => Points.Length > 1 && Haversine(Points[0], Points[^1]) < 150;

    private static readonly Lazy<IReadOnlyList<DemoRoute>> Library = new(Load);

    public static IReadOnlyList<DemoRoute> All => Library.Value;

    public static IReadOnlyList<DemoRoute> For(Sport sport) => All.Where(r => r.Sport == sport).ToList();

    /// <summary>[lat, lng, elevation] at a distance along the route: loops lap round, point-to-point routes turn back.</summary>
    public (double Lat, double Lng, double Ele) At(double meters)
    {
        if (Points.Length == 1 || Length <= 0) return (Points[0][0], Points[0][1], Points[0][2]);
        double d;
        if (IsLoop)
        {
            d = meters % Length;
            if (d < 0) d += Length;
        }
        else
        {
            d = Math.Abs(meters) % (2 * Length);
            if (d > Length) d = 2 * Length - d;
        }

        var i = Array.BinarySearch(Along, d);
        if (i >= 0) return (Points[i][0], Points[i][1], Points[i][2]);
        i = ~i;
        if (i <= 0) return (Points[0][0], Points[0][1], Points[0][2]);
        if (i >= Points.Length) return (Points[^1][0], Points[^1][1], Points[^1][2]);
        var a = Points[i - 1];
        var b = Points[i];
        var span = Along[i] - Along[i - 1];
        var f = span <= 0 ? 0 : (d - Along[i - 1]) / span;
        return (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f, a[2] + (b[2] - a[2]) * f);
    }

    private sealed record RawRoute(string Key, string Name, string Sport, double[][] Points);

    private static IReadOnlyList<DemoRoute> Load()
    {
        using var stream = typeof(DemoRoute).Assembly.GetManifestResourceStream("Bryk.DemoRoutes.json")
            ?? throw new InvalidOperationException("DemoRoutes.json is not embedded.");
        var raw = JsonSerializer.Deserialize<List<RawRoute>>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        return raw.Select(r =>
        {
            var along = new double[r.Points.Length];
            for (var i = 1; i < r.Points.Length; i++)
            {
                along[i] = along[i - 1] + Haversine(r.Points[i - 1], r.Points[i]);
            }

            return new DemoRoute
            {
                Key = r.Key,
                Name = r.Name,
                Sport = Enum.Parse<Sport>(r.Sport),
                Points = r.Points,
                Along = along,
            };
        }).ToList();
    }

    internal static double Haversine(double[] a, double[] b)
    {
        const double R = 6371000;
        double ToRad(double x) => x * Math.PI / 180;
        var dLat = ToRad(b[0] - a[0]);
        var dLng = ToRad(b[1] - a[1]);
        var h = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(ToRad(a[0])) * Math.Cos(ToRad(b[0])) * Math.Pow(Math.Sin(dLng / 2), 2);
        return 2 * R * Math.Asin(Math.Sqrt(h));
    }
}
