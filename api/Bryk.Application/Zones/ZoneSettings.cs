using Bryk.Domain.Entities;

namespace Bryk.Application.Zones;

// GET /zones/settings: everything the Zones page edits. Fractions are of the set's threshold; pace
// fractions are speed relative to threshold (threshold pace / pace), so every set reads low → high effort.
public class ZoneSettingsResponse
{
    public UnitSystem UnitSystem { get; set; }
    public IReadOnlyList<SportZoneSettingsDto> Sports { get; set; } = new List<SportZoneSettingsDto>();
}

public class SportZoneSettingsDto
{
    public Sport Sport { get; set; }
    public bool IsCustomized { get; set; }
    public IReadOnlyList<ZoneSetDto> Sets { get; set; } = new List<ZoneSetDto>();
}

public class ZoneSetDto
{
    public ZoneMetric Metric { get; set; }

    // Swim/run pace: seconds per 100 m / per km. Bike FTP and run critical power: watts. HR: bpm.
    public decimal? Threshold { get; set; }
    public DateOnly? ThresholdUpdatedOn { get; set; }
    public string? ThresholdSource { get; set; }
    public decimal ThresholdMin { get; set; }
    public decimal ThresholdMax { get; set; }
    public bool Optional { get; set; }

    public int ZoneCount { get; set; }
    public IReadOnlyList<decimal> Boundaries { get; set; } = new List<decimal>();
    public IReadOnlyList<decimal> DefaultBoundaries { get; set; } = new List<decimal>();
    public decimal AxisMin { get; set; }
    public decimal AxisMax { get; set; }
    public bool IsCustomized { get; set; }
}

// PUT /zones/{sport}/settings: one entry per set the page changed. A threshold that differs from the
// stored one is saved and stamped today ("Entered manually" unless a source is given). Boundaries null
// (or equal to the defaults) clears that set's overrides.
public class SportZoneSettingsRequest
{
    public List<ZoneSetUpdateDto> Sets { get; set; } = new();
}

public class ZoneSetUpdateDto
{
    public ZoneMetric Metric { get; set; }
    public decimal? Threshold { get; set; }
    public string? ThresholdSource { get; set; }
    public List<decimal>? Boundaries { get; set; }
}

public class UnitSystemRequest
{
    public UnitSystem UnitSystem { get; set; }
}
