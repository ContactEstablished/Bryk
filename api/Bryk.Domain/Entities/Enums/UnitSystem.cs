namespace Bryk.Domain.Entities;

// Display units for pace and distance (swim /100m vs /100yd, run /km vs /mi). Storage is always metric.
public enum UnitSystem
{
    Metric = 0,
    Imperial = 1
}
