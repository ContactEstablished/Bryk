using System.Globalization;
using Bryk.Application.Common;
using Bryk.Application.Training.Load;
using Bryk.Domain.Entities;
using Bryk.Domain.Interfaces;

namespace Bryk.Application.Connections.Whoop;

// ---- Responses ----

/// <summary>One day of WHOOP vitals as written to the athlete's <see cref="DailyWellness"/> row.</summary>
public class WhoopImportedDay
{
    public DateOnly Date { get; set; }
    public int? RecoveryScore { get; set; }
    public decimal? DayStrain { get; set; }
    public decimal? SkinTempCelsius { get; set; }
    public int? Steps { get; set; }
    public int? RestingHr { get; set; }
    public int? HrvMs { get; set; }
    public decimal? SleepHours { get; set; }
    public int? SleepScore { get; set; }
    public int? CaloriesBurned { get; set; }
    public int? AvgHr { get; set; }
}

public class WhoopSyncResponse
{
    public DateTimeOffset From { get; set; }
    public DateTimeOffset To { get; set; }
    public string? AccountName { get; set; }
    /// <summary>Days whose wellness row was created or updated.</summary>
    public int DaysUpdated { get; set; }
    public int WorkoutsImported { get; set; }
    public int WorkoutsSkipped { get; set; }
    public IReadOnlyList<WhoopImportedDay> Days { get; set; } = Array.Empty<WhoopImportedDay>();
    public IReadOnlyList<SyncedActivityResponse> Workouts { get; set; } = Array.Empty<SyncedActivityResponse>();
}

public interface IWhoopImportService
{
    /// <summary>
    /// Pulls the last <paramref name="days"/> (1–30) days from WHOOP and saves them into Bryk: recovery,
    /// resting HR, HRV, sleep, calories and average HR into the daily wellness rows, and scored workouts in
    /// sports Bryk tracks as completed workouts. Safe to re-run. 409 when WHOOP is not connected.
    /// </summary>
    Task<WhoopSyncResponse> SyncAsync(int days, CancellationToken ct = default);
}

// ---- Pure mapping (unit-tested) ----

public static class WhoopMapper
{
    public const string Scored = "SCORED";

    /// <summary>Marker written into an imported workout's notes; it is how a re-sync recognises it.</summary>
    public static string WorkoutMarker(Guid whoopId) => $"whoop:{whoopId:N}";

    /// <summary>
    /// Maps supported WHOOP v2 sport names to completed workout sports.
    /// </summary>
    public static Sport? MapSport(string? sportName)
    {
        if (string.IsNullOrWhiteSpace(sportName))
        {
            return null;
        }
        var s = sportName.Trim().ToLowerInvariant().Replace('_', '-').Replace(' ', '-');
        if (s is "walk" or "walking" or "indoor-walking" or "outdoor-walking" or "power-walking" or "weighted-walking")
        {
            return Sport.Walking;
        }
        if (s is "yoga" || s.EndsWith("-yoga", StringComparison.Ordinal))
        {
            return Sport.Yoga;
        }
        if (s is "pilates" || s.EndsWith("-pilates", StringComparison.Ordinal))
        {
            return Sport.Pilates;
        }
        if (s is "triathlon" or "duathlon")
        {
            return Sport.Triathlon;
        }
        if (s.Contains("swim"))
        {
            return Sport.Swim;
        }
        if (s.Contains("cycl") || s.Contains("bik") || s is "spin" or "spinning" or "assault-bike")
        {
            return Sport.Bike;
        }
        if (s.Contains("run") || s is "track-and-field")
        {
            return Sport.Run;
        }
        if (s.Contains("weight") || s.Contains("lift") || s.Contains("strength") || s.Contains("functional")
            || s is "crossfit" or "f45-training" or "barry's" or "hiit" or "circuit-training" or "powerlifting")
        {
            return Sport.Strength;
        }
        return null;
    }

    /// <summary>Converts a WHOOP instant to the athlete's local calendar date using the record's own offset.</summary>
    public static DateOnly LocalDate(DateTimeOffset instant, string? timezoneOffset)
    {
        var local = TryParseOffset(timezoneOffset, out var offset) ? instant.ToOffset(offset) : instant;
        return DateOnly.FromDateTime(local.DateTime);
    }

    /// <summary>
    /// The day a WHOOP cycle belongs to. A cycle starts when the athlete falls asleep (usually late the night
    /// before) and runs to the next sleep, so its day is the local date twelve hours after it starts.
    /// </summary>
    public static DateOnly CycleDate(WhoopCycle cycle) => LocalDate(cycle.Start.AddHours(12), cycle.TimezoneOffset);

    /// <summary>
    /// Folds cycles, recoveries and sleeps into one row per day. A day's sleep and recovery come from the main
    /// (non-nap) sleep that ended that morning; calories, strain and average HR come from that day's cycle.
    /// </summary>
    public static IReadOnlyList<WhoopImportedDay> BuildDays(WhoopDataResponse data)
    {
        var days = new SortedDictionary<DateOnly, WhoopImportedDay>();
        WhoopImportedDay Day(DateOnly d) => days.TryGetValue(d, out var x) ? x : days[d] = new WhoopImportedDay { Date = d };

        var cycleDates = new Dictionary<long, DateOnly>();
        foreach (var cycle in data.Cycles)
        {
            var date = CycleDate(cycle);
            cycleDates[cycle.Id] = date;
            if (cycle.ScoreState != Scored || cycle.Score is null)
            {
                continue;
            }
            var day = Day(date);
            day.DayStrain = cycle.Score.Strain is { } strain ? Math.Round(strain, 1) : null;
            day.CaloriesBurned = cycle.Score.Kilojoule is { } kj ? (int)Math.Round(kj / 4.184m) : null;
            day.AvgHr = cycle.Score.AverageHeartRate;
            day.Steps = cycle.StepCount ?? day.Steps;
        }

        var sleepDates = new Dictionary<Guid, DateOnly>();
        // Longest main sleep wins when a day has two (split nights).
        foreach (var sleep in data.Sleeps.Where(s => !s.Nap).OrderBy(s => s.End - s.Start))
        {
            var date = LocalDate(sleep.End, sleep.TimezoneOffset);
            sleepDates[sleep.Id] = date;
            if (sleep.ScoreState != Scored || sleep.Score?.StageSummary is not { } stages)
            {
                continue;
            }
            var asleepMs = (stages.TotalLightSleepTimeMilli ?? 0) + (stages.TotalSlowWaveSleepTimeMilli ?? 0) + (stages.TotalRemSleepTimeMilli ?? 0);
            if (asleepMs <= 0)
            {
                continue;
            }
            var day = Day(date);
            day.SleepHours = Math.Round(asleepMs / 3_600_000m, 2);
            day.SleepScore = sleep.Score.SleepPerformancePercentage is { } perf ? (int)Math.Round(perf) : null;
        }

        foreach (var recovery in data.Recoveries)
        {
            if (recovery.ScoreState != Scored || recovery.Score is not { } score || score.UserCalibrating == true)
            {
                continue;
            }
            DateOnly date;
            if (sleepDates.TryGetValue(recovery.SleepId, out var sleepDate))
            {
                date = sleepDate;
            }
            else if (cycleDates.TryGetValue(recovery.CycleId, out var cycleDate))
            {
                date = cycleDate;
            }
            else
            {
                continue;
            }
            var day = Day(date);
            day.RecoveryScore = score.RecoveryScore is { } r ? (int)Math.Round(r) : null;
            day.RestingHr = score.RestingHeartRate is { } rhr ? (int)Math.Round(rhr) : null;
            if (score.SkinTempCelsius is { } temp) day.SkinTempCelsius = Math.Round(temp, 2);
            day.HrvMs = score.HrvRmssdMilli is { } hrv ? (int)Math.Round(hrv) : null;
        }

        return days.Values.ToList();
    }

    /// <summary>Copies WHOOP's values onto a wellness row. Only fields WHOOP measured are touched; manual entries (soreness, weight, notes) are left alone.</summary>
    public static bool ApplyTo(WhoopImportedDay day, DailyWellness row)
    {
        var changed = false;
        void Set<T>(T? value, Func<T?> get, Action<T?> set) where T : struct
        {
            if (value is null || Nullable.Equals(get(), value))
            {
                return;
            }
            set(value);
            changed = true;
        }
        Set(day.RestingHr, () => row.RestingHr, v => row.RestingHr = v);
        Set(day.HrvMs, () => row.HrvMs, v => row.HrvMs = v);
        Set(day.SleepHours, () => row.SleepHours, v => row.SleepHours = v);
        Set(day.SleepScore, () => row.SleepScore, v => row.SleepScore = v);
        Set(day.CaloriesBurned, () => row.CaloriesBurned, v => row.CaloriesBurned = v);
        Set(day.AvgHr, () => row.AvgHr, v => row.AvgHr = v);
        Set(day.DayStrain, () => row.WhoopDayStrain, v => row.WhoopDayStrain = v);
        Set(day.SkinTempCelsius, () => row.SkinTempCelsius, v => row.SkinTempCelsius = v);
        Set(day.Steps, () => row.Steps, v => row.Steps = v);
        return changed;
    }

    public static string WorkoutNotes(WhoopWorkout w)
    {
        var name = string.IsNullOrWhiteSpace(w.SportName) ? "workout" : w.SportName.Replace('-', ' ');
        var strain = w.Score?.Strain is { } s ? $" · strain {s.ToString("0.0", CultureInfo.InvariantCulture)}" : string.Empty;
        return $"Imported from WHOOP ({name}){strain} · {WorkoutMarker(w.Id)}";
    }

    public static bool TryParseOffset(string? text, out TimeSpan offset)
    {
        offset = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        var t = text.Trim();
        var negative = t.StartsWith('-');
        t = t.TrimStart('+', '-');
        if (!TimeSpan.TryParseExact(t, ["hh\\:mm", "hhmm", "hh"], CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }
        offset = negative ? parsed.Negate() : parsed;
        return true;
    }
}

// ---- Service ----

public class WhoopImportService(
    ICurrentUserService currentUser,
    IWhoopService whoop,
    IDailyWellnessRepository wellnessRepo,
    IWorkoutRepository workoutRepo,
    ILoadService loadService,
    IUnitOfWork unitOfWork) : IWhoopImportService
{
    public async Task<WhoopSyncResponse> SyncAsync(int days, CancellationToken ct = default)
    {
        var athleteId = currentUser.GetCurrentAthleteId();
        var data = await whoop.GetDataAsync(days, ct);

        // Vitals → daily wellness rows.
        var builtDays = WhoopMapper.BuildDays(data);
        var updated = 0;
        foreach (var day in builtDays)
        {
            var row = await wellnessRepo.GetByAthleteAndDateTrackedAsync(athleteId, day.Date, ct);
            if (row is null)
            {
                row = new DailyWellness { Id = Guid.NewGuid(), AthleteId = athleteId, Date = day.Date };
                WhoopMapper.ApplyTo(day, row);
                await wellnessRepo.AddAsync(row, ct);
                updated++;
            }
            else if (WhoopMapper.ApplyTo(day, row))
            {
                wellnessRepo.Update(row);
                updated++;
            }
        }

        // Workouts → completed workouts, unless already imported or already logged (e.g. synced from Garmin).
        var fromDate = DateOnly.FromDateTime(data.From.UtcDateTime).AddDays(-1);
        var toDate = DateOnly.FromDateTime(data.To.UtcDateTime).AddDays(1);
        var existing = (await workoutRepo.GetByAthleteInRangeAsync(athleteId, fromDate, toDate, ct)).ToList();

        var results = new List<SyncedActivityResponse>();
        var imported = 0;
        var skipped = 0;
        foreach (var w in data.Workouts.OrderBy(w => w.Start))
        {
            var date = WhoopMapper.LocalDate(w.Start, w.TimezoneOffset);
            var result = new SyncedActivityResponse
            {
                ExternalId = w.Id.ToString(),
                Name = w.SportName?.Replace('-', ' '),
                Type = w.SportName,
                StartTimeLocal = LocalStart(w),
            };
            results.Add(result);

            var marker = WhoopMapper.WorkoutMarker(w.Id);
            decimal? strain = w.ScoreState == WhoopMapper.Scored && w.Score?.Strain is { } measured
                ? Math.Round(measured, 1) : null;
            var previous = existing.FirstOrDefault(e => e.Notes?.Contains(marker, StringComparison.Ordinal) == true);
            if (previous is not null)
            {
                result.Outcome = "skipped";
                result.WorkoutId = previous.Id;
                result.Message = "Already in Bryk";
                if (strain.HasValue && previous.WhoopWorkoutStrain != strain)
                {
                    var tracked = await workoutRepo.GetByIdTrackedAsync(previous.Id, ct);
                    if (tracked is not null) tracked.WhoopWorkoutStrain = strain;
                }
                skipped++;
                continue;
            }

            var sport = WhoopMapper.MapSport(w.SportName);
            if (sport is null)
            {
                result.Outcome = "skipped";
                result.Message = "Not a sport Bryk tracks";
                skipped++;
                continue;
            }
            if (w.ScoreState != WhoopMapper.Scored)
            {
                result.Outcome = "skipped";
                result.Message = "WHOOP hasn't scored it yet";
                skipped++;
                continue;
            }

            var duplicate = existing.FirstOrDefault(e => e.Sport == sport && e.CompletedDate == date);
            if (duplicate is not null)
            {
                result.Outcome = "skipped";
                result.WorkoutId = duplicate.Id;
                result.Message = $"{sport} already logged that day";
                skipped++;
                continue;
            }

            var workout = new Workout
            {
                Id = Guid.NewGuid(),
                AthleteId = athleteId,
                Sport = sport.Value,
                CompletedDate = date,
                ActualDurationSeconds = (int)Math.Round((w.End - w.Start).TotalSeconds),
                ActualDistanceMeters = w.Score?.DistanceMeter is { } m && m > 0 ? (int)Math.Round(m) : null,
                AvgHr = w.Score?.AverageHeartRate,
                MaxHr = w.Score?.MaxHeartRate,
                WhoopWorkoutStrain = strain,
                Notes = WhoopMapper.WorkoutNotes(w),
            };
            workout.ComputedLoad = await loadService.ComputeActualLoadAsync(workout, ct);
            await workoutRepo.AddAsync(workout, ct);
            existing.Add(workout);

            result.Outcome = "imported";
            result.WorkoutId = workout.Id;
            result.Message = "Imported as unplanned";
            imported++;
        }

        await unitOfWork.SaveChangesAsync(ct);

        return new WhoopSyncResponse
        {
            From = data.From,
            To = data.To,
            AccountName = data.Profile is { } p ? $"{p.FirstName} {p.LastName}".Trim() : null,
            DaysUpdated = updated,
            WorkoutsImported = imported,
            WorkoutsSkipped = skipped,
            Days = builtDays,
            Workouts = results,
        };
    }

    private static string LocalStart(WhoopWorkout w)
    {
        var local = WhoopMapper.TryParseOffset(w.TimezoneOffset, out var o) ? w.Start.ToOffset(o) : w.Start;
        return local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
    }

}
