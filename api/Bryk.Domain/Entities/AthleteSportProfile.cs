using Bryk.Domain.Interfaces;

namespace Bryk.Domain.Entities;

public class AthleteSportProfile : IAuditable
{
    public Guid Id { get; set; }
    public Guid AthleteId { get; set; }
    public Sport Sport { get; set; }
    public bool IsActive { get; set; } = true;
    public decimal? ThresholdValue { get; set; }
    public decimal? Lt1 { get; set; }
    public decimal? Lt2 { get; set; }
    public string? CustomZonesJson { get; set; }

    // Threshold provenance for the Zones page: when each threshold was last set and how
    // ("20-min test", "Entered manually"). ThresholdValue is the sport's primary threshold
    // (swim CSS pace s/100 m, bike FTP W, run threshold pace s/km); Lt2 is threshold heart rate.
    public DateOnly? ThresholdUpdatedOn { get; set; }
    public string? ThresholdSource { get; set; }
    public DateOnly? Lt2UpdatedOn { get; set; }
    public string? Lt2Source { get; set; }

    // Run only, optional: critical power (W) from a watch or foot pod.
    public decimal? CriticalPower { get; set; }
    public DateOnly? CriticalPowerUpdatedOn { get; set; }
    public string? CriticalPowerSource { get; set; }

    public Athlete Athlete { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
