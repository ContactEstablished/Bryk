using Bryk.Domain.Entities;

namespace Bryk.Application.Coach;

public static class CoachProposalTypes
{
    public const string Move = "move";       // reschedule to NewDate
    public const string Shorten = "shorten"; // NewDurationMinutes < current
    public const string Extend = "extend";   // NewDurationMinutes > current
    public const string Remove = "remove";   // drop the session: a rest day
    public const string Swap = "swap";       // exchange dates with OtherWorkoutId

    public static readonly string[] All = [Move, Shorten, Extend, Remove, Swap];
}

// ---------- Evidence (computed from real data, never by the model) ----------

public class CoachYesterdayDto
{
    public DateOnly Date { get; set; }
    public decimal? SleepHours { get; set; }
    public decimal? SleepHoursAvg { get; set; }   // 7-day average, for "vs usual"
    public int? HrvMs { get; set; }
    public decimal? HrvAvg { get; set; }
    public int? RestingHr { get; set; }
    public decimal? RestingHrAvg { get; set; }
    public int? Soreness { get; set; }
    public string Activity { get; set; } = "Rest day";   // what was done yesterday, e.g. "Run · easy aerobic"
}

public class CoachThisWeekDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public int SessionsPlanned { get; set; }       // planned sessions due by To
    public int SessionsDone { get; set; }          // completed (green + yellow)
    public int CutShort { get; set; }              // yellow
    public int Missed { get; set; }                // red
    public int Unplanned { get; set; }             // completed with no plan
    public decimal ActualLoad { get; set; }
    public decimal PlannedLoadToDate { get; set; }
    public IReadOnlyList<string> MissedSessions { get; set; } = [];   // "Wed swim"
    public IReadOnlyList<string> CutShortSessions { get; set; } = []; // "Thu run"
}

public class CoachWeekLoadDto
{
    public DateOnly WeekStart { get; set; }
    public decimal ActualLoad { get; set; }
    public decimal PlannedLoad { get; set; }
}

public class CoachSixWeeksDto
{
    public IReadOnlyList<CoachWeekLoadDto> Weeks { get; set; } = [];
    public decimal? CtlNow { get; set; }
    public decimal? CtlChange { get; set; }
    public decimal? AtlNow { get; set; }
    public decimal? TsbNow { get; set; }
    public decimal? Acwr { get; set; }
    public string? AcwrBand { get; set; }          // low | sweet-spot | caution | high
}

public class CoachEvidenceDto
{
    public CoachYesterdayDto Yesterday { get; set; } = new();
    public CoachThisWeekDto ThisWeek { get; set; } = new();
    public CoachSixWeeksDto SixWeeks { get; set; } = new();
}

// ---------- The week being planned ----------

public class CoachPlanSessionDto
{
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public Sport Sport { get; set; }
    public string Title { get; set; } = string.Empty;
    public int? DurationMinutes { get; set; }
    public decimal Load { get; set; }
}

public class CoachPlanWeekDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public decimal PlannedLoad { get; set; }
    public IReadOnlyList<CoachPlanSessionDto> Sessions { get; set; } = [];
}

// ---------- Proposals ----------

public class CoachProposalDto
{
    public string Id { get; set; } = string.Empty;          // p1, p2 … (stable within a review)
    public string Type { get; set; } = string.Empty;        // CoachProposalTypes
    public Guid PlannedWorkoutId { get; set; }
    public Guid? OtherWorkoutId { get; set; }               // swap only
    public string Title { get; set; } = string.Empty;       // "Move Thursday intervals to Friday"
    public string SessionTitle { get; set; } = string.Empty;
    public Sport Sport { get; set; }
    public string FromLabel { get; set; } = string.Empty;   // "Thu" / "75 min"
    public string ToLabel { get; set; } = string.Empty;     // "Fri" / "60 min"
    public DateOnly? NewDate { get; set; }
    public int? NewDurationMinutes { get; set; }
    public decimal LoadDelta { get; set; }                  // effect on the week's planned load
    public string Reason { get; set; } = string.Empty;
    public IReadOnlyList<string> Evidence { get; set; } = [];
}

// ---------- The coach's analysis (model-written prose) ----------

public static class CoachRecoveryCalls
{
    public static readonly string[] All = ["push", "steady", "ease off", "rest"];
}

public class CoachAnalysisDto
{
    public string Overview { get; set; } = string.Empty;
    public IReadOnlyList<string> Strengths { get; set; } = [];
    public IReadOnlyList<string> WorkOn { get; set; } = [];
    public string? RecoveryCall { get; set; }                // CoachRecoveryCalls, or null if the model gave something else
    public string Recovery { get; set; } = string.Empty;
    public string? RaceOutlook { get; set; }
}

public class CoachReviewResponse
{
    public Guid Id { get; set; }
    public DateTime GeneratedAtUtc { get; set; }
    public string Model { get; set; } = string.Empty;
    public string Headline { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public CoachAnalysisDto? Analysis { get; set; }         // null on reviews written before the analysis existed
    public CoachEvidenceDto Evidence { get; set; } = new();
    public CoachPlanWeekDto PlanWeek { get; set; } = new();
    public IReadOnlyList<CoachProposalDto> Proposals { get; set; } = [];

    public string Status { get; set; } = "open";            // open | applied
    public DateTime? AppliedAtUtc { get; set; }
    public IReadOnlyList<string> AppliedProposalIds { get; set; } = [];
    public bool CanUndo { get; set; }
}

public class CoachApplyRequest
{
    public IReadOnlyList<string> ProposalIds { get; set; } = [];
}

// ---------- Persistence shape ----------

/// <summary>A planned workout's editable fields as they were before Apply — enough to undo.</summary>
public class PlannedWorkoutSnapshot
{
    public Guid Id { get; set; }
    public Guid TrainingPlanId { get; set; }
    public Sport Sport { get; set; }
    public DateOnly ScheduledDate { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int? PlannedDurationMinutes { get; set; }
    public decimal? PlannedLoad { get; set; }
    public bool Removed { get; set; }
}

public class StoredCoachReview
{
    public CoachReviewResponse Review { get; set; } = new();
    public List<PlannedWorkoutSnapshot> UndoSnapshots { get; set; } = [];
}
