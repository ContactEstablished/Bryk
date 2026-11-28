using Bryk.Domain.Interfaces;

namespace Bryk.Domain.Entities;

// A per-athlete-per-sport-per-metric training-zone override (ADR-0004 §1). Rows exist only where the
// athlete has customized a zone away from the default; absence means "use the computed default".
// Bounds are stored as a FRACTION of the metric's threshold (0.55 = 55% of FTP), so zones follow when a
// threshold changes. Pace is stored as speed relative to threshold (threshold pace / pace), so for every
// metric a higher fraction is a harder effort: Z1 starts at 0, the top zone is open (UpperPct null). AthleteId is denormalized + indexed with no FK to Athlete,
// matching PlannedWorkout/Workout (avoids a SQL Server multiple-cascade-path diamond).
public class AthleteSportZone : IAuditable
{
    public Guid Id { get; set; }
    public Guid AthleteId { get; set; }
    public Sport Sport { get; set; }
    public int ZoneNumber { get; set; }
    public ZoneMetric Metric { get; set; }
    public decimal LowerPct { get; set; }
    public decimal? UpperPct { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
