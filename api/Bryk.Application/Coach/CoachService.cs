using Bryk.Application.Analytics;
using Bryk.Application.Calendar;
using Bryk.Application.Common;
using Bryk.Application.Wellness;
using Bryk.Domain.Entities;
using Bryk.Domain.Interfaces;

namespace Bryk.Application.Coach;

/// <summary>
/// The weekly review. Evidence numbers come straight from the existing analytics, calendar and wellness
/// services; only the summary wording and the proposals come from the model, and every proposal is
/// validated against the real plan before it is shown (<see cref="CoachProposalParser"/>).
/// </summary>
public class CoachService(
    ICurrentUserService currentUser,
    IAnalyticsService analytics,
    ICalendarService calendar,
    IWellnessService wellness,
    ITrainingPlanRepository plans,
    IEventRepository events,
    IGoalRepository goals,
    IUnitOfWork unitOfWork,
    ICoachLlm llm,
    ICoachReviewStore store,
    TimeProvider? clock = null) : ICoachService
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>
    /// Which days count as "this week" and which week is being planned. Mid-week, the plan week is next
    /// Monday–Sunday. On a Monday the week just finished is the evidence and the week starting today is
    /// the one to adjust, so a Monday review isn't looking at a one-day-old week.
    /// </summary>
    public static (DateOnly RecentFrom, DateOnly RecentTo, DateOnly PlanFrom, DateOnly PlanTo) Windows(DateOnly today)
    {
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        return today == monday
            ? (today.AddDays(-7), today.AddDays(-1), today, today.AddDays(6))
            : (monday, today, monday.AddDays(7), monday.AddDays(13));
    }

    public static string? AcwrBand(decimal? acwr) => acwr switch
    {
        null => null,
        < 0.8m => "low",
        <= 1.3m => "sweet-spot",
        <= 1.5m => "caution",
        _ => "high",
    };

    public async Task<CoachReviewResponse?> GetLatestAsync(CancellationToken ct = default)
    {
        var stored = await store.GetLatestAsync(currentUser.GetCurrentAthleteId(), ct);
        return stored?.Review;
    }

    public async Task<CoachReviewResponse> RunReviewAsync(CancellationToken ct = default)
    {
        var athleteId = currentUser.GetCurrentAthleteId();
        var today = DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
        var (recentFrom, recentTo, planFrom, planTo) = Windows(today);

        var feed = await calendar.GetFeedAsync(recentFrom, planTo, ct);
        var items = feed.Days.SelectMany(d => d.Items.Select(i => (d.Date, Item: i))).ToList();

        // ---- Plan week ----
        var loadById = items.Where(x => x.Item.Kind == CalendarItemKind.Planned)
            .GroupBy(x => x.Item.Id).ToDictionary(g => g.Key, g => g.First().Item.Load ?? 0m);
        var planned = await plans.GetPlannedWorkoutsInRangeAsync(athleteId, planFrom, planTo, ct);
        var planWeek = new CoachPlanWeekDto
        {
            From = planFrom,
            To = planTo,
            Sessions = planned.OrderBy(p => p.ScheduledDate).ThenBy(p => p.Title).Select(p => new CoachPlanSessionDto
            {
                Id = p.Id,
                Date = p.ScheduledDate,
                Sport = p.Sport,
                Title = p.Title,
                DurationMinutes = p.PlannedDurationMinutes,
                Load = Math.Round(loadById.GetValueOrDefault(p.Id, p.PlannedLoad ?? 0m), 0),
            }).ToList(),
        };
        planWeek.PlannedLoad = planWeek.Sessions.Sum(s => s.Load);

        // ---- This week ----
        var recent = items.Where(x => x.Date >= recentFrom && x.Date <= recentTo).ToList();
        var recentPlanned = recent.Where(x => x.Item.Kind == CalendarItemKind.Planned && x.Item.Compliance != ComplianceBucket.Grey).ToList();
        var recentDone = recent.Where(x => x.Item.Kind == CalendarItemKind.Completed).ToList();
        var thisWeek = new CoachThisWeekDto
        {
            From = recentFrom,
            To = recentTo,
            SessionsPlanned = recentPlanned.Count,
            SessionsDone = recentPlanned.Count(x => x.Item.Compliance is ComplianceBucket.Green or ComplianceBucket.Yellow),
            CutShort = recentPlanned.Count(x => x.Item.Compliance == ComplianceBucket.Yellow),
            Missed = recentPlanned.Count(x => x.Item.Compliance == ComplianceBucket.Red),
            Unplanned = recentDone.Count(x => x.Item.IsUnplanned),
            ActualLoad = Math.Round(recentDone.Sum(x => x.Item.Load ?? 0m), 0),
            PlannedLoadToDate = Math.Round(recentPlanned.Sum(x => x.Item.Load ?? 0m), 0),
            MissedSessions = recentPlanned.Where(x => x.Item.Compliance == ComplianceBucket.Red).Select(x => ShortLabel(x.Date, x.Item)).ToList(),
            CutShortSessions = recentPlanned.Where(x => x.Item.Compliance == ComplianceBucket.Yellow).Select(x => ShortLabel(x.Date, x.Item)).ToList(),
        };

        // ---- Yesterday ----
        var summary = await wellness.GetSummaryAsync(ct);
        var yesterdayDate = today.AddDays(-1);
        var y = summary.Days.FirstOrDefault(d => d.Date == yesterdayDate);
        var yesterday = new CoachYesterdayDto
        {
            Date = yesterdayDate,
            SleepHours = y?.SleepHours,
            HrvMs = y?.HrvMs,
            RestingHr = y?.RestingHr,
            Soreness = y?.Soreness,
            SleepHoursAvg = Round1(summary.SleepHours.Average),
            HrvAvg = Round1(summary.HrvMs.Average),
            RestingHrAvg = Round1(summary.RestingHr.Average),
            Activity = items.Where(x => x.Date == yesterdayDate && x.Item.Kind == CalendarItemKind.Completed)
                .Select(x => x.Item.Title).DefaultIfEmpty("Rest day").Aggregate((a, b) => $"{a} + {b}"),
        };

        // ---- Six weeks ----
        var weekly = await analytics.GetWeeklyLoadAsync(6, ct);
        var pmc = await analytics.GetPmcAsync(today.AddDays(-42), today, ct);
        var sixWeeks = new CoachSixWeeksDto
        {
            Weeks = weekly.Weeks.Select(w => new CoachWeekLoadDto
            {
                WeekStart = w.WeekStart,
                ActualLoad = Math.Round(w.ActualLoad, 0),
                PlannedLoad = Math.Round(w.PlannedLoad, 0),
            }).ToList(),
            CtlNow = Round1(pmc.Current?.Ctl),
            AtlNow = Round1(pmc.Current?.Atl),
            TsbNow = Round1(pmc.Current?.Tsb),
            CtlChange = pmc.Current is not null && pmc.Series.Count > 0 ? Round1(pmc.Current.Ctl - pmc.Series[0].Ctl) : null,
            Acwr = pmc.Current?.Acwr is { } a ? Math.Round(a, 2) : null,
        };
        sixWeeks.AcwrBand = AcwrBand(sixWeeks.Acwr);

        var evidence = new CoachEvidenceDto { Yesterday = yesterday, ThisWeek = thisWeek, SixWeeks = sixWeeks };

        // ---- Events and goals ----
        var upcomingEvents = (await events.GetByAthleteIdAsync(athleteId, ct))
            .Where(e => e.EventDate >= today).OrderBy(e => e.EventDate).Take(3)
            .Select(e => new
            {
                e.Name,
                Date = e.EventDate,
                WeeksOut = (e.EventDate.DayNumber - today.DayNumber) / 7,
                Priority = e.Priority.ToString(),
                Sport = e.Sport?.ToString(),
                Distance = e.TriathlonDistance?.ToString() ?? e.CustomDistanceName,
            }).ToList();
        var athleteGoals = (await goals.GetByAthleteIdAsync(athleteId, ct))
            .Where(g => g.TargetDate is null || g.TargetDate >= today)
            .Select(g => new { g.Description, g.TargetDate }).ToList();

        var context = new
        {
            today,
            todayWeekday = today.DayOfWeek.ToString(),
            yesterday,
            wellnessLast14Days = summary.Days,
            thisWeek = new
            {
                thisWeek.From,
                thisWeek.To,
                totals = thisWeek,
                sessions = recent.Where(x => x.Item.Kind != CalendarItemKind.Event).Select(x => new
                {
                    x.Date,
                    weekday = x.Date.DayOfWeek.ToString(),
                    kind = x.Item.Kind.ToString(),
                    x.Item.Sport,
                    x.Item.Title,
                    load = Round0(x.Item.Load),
                    plannedLoad = Round0(x.Item.PlannedLoad),
                    compliance = x.Item.Kind == CalendarItemKind.Planned ? x.Item.Compliance?.ToString().ToLowerInvariant() : null,
                }),
            },
            sixWeeks,
            upcomingEvents,
            goals = athleteGoals,
            planWeek = new
            {
                planWeek.From,
                planWeek.To,
                planWeek.PlannedLoad,
                sessions = planWeek.Sessions.Select(s => new
                {
                    id = s.Id,
                    s.Date,
                    weekday = s.Date.DayOfWeek.ToString(),
                    s.Sport,
                    s.Title,
                    durationMinutes = s.DurationMinutes,
                    s.Load,
                }),
            },
        };

        var raw = await llm.CompleteAsync(CoachPrompt.System, CoachPrompt.BuildUser(context), ct);
        var parsed = CoachProposalParser.Parse(raw, planWeek);

        var review = new CoachReviewResponse
        {
            Id = Guid.NewGuid(),
            GeneratedAtUtc = _clock.GetUtcNow().UtcDateTime,
            Model = llm.Model,
            Headline = parsed.Headline,
            Summary = parsed.Summary,
            Analysis = parsed.Analysis,
            Evidence = evidence,
            PlanWeek = planWeek,
            Proposals = parsed.Proposals,
        };
        await store.SaveAsync(athleteId, new StoredCoachReview { Review = review }, ct);
        return review;
    }

    public async Task<CoachReviewResponse> ApplyAsync(CoachApplyRequest request, CancellationToken ct = default)
    {
        var athleteId = currentUser.GetCurrentAthleteId();
        var stored = await store.GetLatestAsync(athleteId, ct) ?? throw new KeyNotFoundException("No coach review to apply.");
        var review = stored.Review;
        if (review.Status == "applied") throw new InvalidOperationException("This review has already been applied.");

        var accepted = review.Proposals.Where(p => request.ProposalIds.Contains(p.Id)).ToList();
        if (accepted.Count == 0) throw new ArgumentException("Accept at least one change to apply.");

        var sessions = (await plans.GetPlannedWorkoutsInRangeAsync(athleteId, review.PlanWeek.From, review.PlanWeek.To, ct))
            .ToDictionary(p => p.Id);
        var loadById = review.PlanWeek.Sessions.ToDictionary(s => s.Id, s => s.Load);
        var snapshots = new Dictionary<Guid, PlannedWorkoutSnapshot>();

        PlannedWorkout Get(Guid id)
        {
            if (!sessions.TryGetValue(id, out var pw))
                throw new InvalidOperationException("A session in this review has changed since it was written. Run a new review.");
            snapshots.TryAdd(id, Snapshot(pw));
            return pw;
        }

        foreach (var p in accepted)
        {
            var pw = Get(p.PlannedWorkoutId);
            switch (p.Type)
            {
                case CoachProposalTypes.Move:
                    pw.ScheduledDate = p.NewDate!.Value;
                    plans.UpdatePlannedWorkout(pw);
                    break;
                case CoachProposalTypes.Shorten:
                case CoachProposalTypes.Extend:
                    var oldMinutes = pw.PlannedDurationMinutes ?? p.NewDurationMinutes!.Value;
                    var oldLoad = loadById.GetValueOrDefault(pw.Id, pw.PlannedLoad ?? 0m);
                    pw.PlannedDurationMinutes = p.NewDurationMinutes;
                    if (oldMinutes > 0 && oldLoad > 0)
                        pw.PlannedLoad = Math.Round(oldLoad * p.NewDurationMinutes!.Value / oldMinutes, 0);
                    plans.UpdatePlannedWorkout(pw);
                    break;
                case CoachProposalTypes.Swap:
                    var other = Get(p.OtherWorkoutId!.Value);
                    (pw.ScheduledDate, other.ScheduledDate) = (other.ScheduledDate, pw.ScheduledDate);
                    plans.UpdatePlannedWorkout(pw);
                    plans.UpdatePlannedWorkout(other);
                    break;
                case CoachProposalTypes.Remove:
                    snapshots[pw.Id].Removed = true;
                    plans.RemovePlannedWorkout(pw);
                    break;
            }
        }

        await unitOfWork.SaveChangesAsync(ct);

        review.Status = "applied";
        review.AppliedAtUtc = _clock.GetUtcNow().UtcDateTime;
        review.AppliedProposalIds = accepted.Select(p => p.Id).ToList();
        review.CanUndo = true;
        stored.UndoSnapshots = snapshots.Values.ToList();
        await store.SaveAsync(athleteId, stored, ct);
        return review;
    }

    public async Task<CoachReviewResponse> UndoAsync(CancellationToken ct = default)
    {
        var athleteId = currentUser.GetCurrentAthleteId();
        var stored = await store.GetLatestAsync(athleteId, ct) ?? throw new KeyNotFoundException("No coach review.");
        var review = stored.Review;
        if (review.Status != "applied" || stored.UndoSnapshots.Count == 0)
            throw new InvalidOperationException("There is nothing to undo.");

        var dates = stored.UndoSnapshots.Select(s => s.ScheduledDate).Append(review.PlanWeek.From).Append(review.PlanWeek.To).ToList();
        var current = (await plans.GetPlannedWorkoutsInRangeAsync(athleteId, dates.Min(), dates.Max(), ct)).ToDictionary(p => p.Id);

        foreach (var s in stored.UndoSnapshots)
        {
            if (s.Removed)
            {
                // Structure (blocks) isn't restored for a removed session; its duration and load are.
                await plans.AddPlannedWorkoutAsync(new PlannedWorkout
                {
                    Id = s.Id,
                    AthleteId = athleteId,
                    TrainingPlanId = s.TrainingPlanId,
                    Sport = s.Sport,
                    ScheduledDate = s.ScheduledDate,
                    Title = s.Title,
                    Description = s.Description,
                    PlannedDurationMinutes = s.PlannedDurationMinutes,
                    PlannedLoad = s.PlannedLoad,
                }, ct);
                continue;
            }

            if (!current.TryGetValue(s.Id, out var pw)) continue; // deleted elsewhere since; nothing to restore
            pw.ScheduledDate = s.ScheduledDate;
            pw.PlannedDurationMinutes = s.PlannedDurationMinutes;
            pw.PlannedLoad = s.PlannedLoad;
            plans.UpdatePlannedWorkout(pw);
        }

        await unitOfWork.SaveChangesAsync(ct);

        review.Status = "open";
        review.AppliedAtUtc = null;
        review.AppliedProposalIds = [];
        review.CanUndo = false;
        stored.UndoSnapshots = [];
        await store.SaveAsync(athleteId, stored, ct);
        return review;
    }

    private static PlannedWorkoutSnapshot Snapshot(PlannedWorkout pw) => new()
    {
        Id = pw.Id,
        TrainingPlanId = pw.TrainingPlanId,
        Sport = pw.Sport,
        ScheduledDate = pw.ScheduledDate,
        Title = pw.Title,
        Description = pw.Description,
        PlannedDurationMinutes = pw.PlannedDurationMinutes,
        PlannedLoad = pw.PlannedLoad,
    };

    private static string ShortLabel(DateOnly date, CalendarItemDto item) =>
        $"{date:ddd} {(item.Sport?.ToString() ?? "session").ToLowerInvariant()}";

    private static decimal? Round1(decimal? v) => v is { } d ? Math.Round(d, 1) : null;
    private static decimal? Round0(decimal? v) => v is { } d ? Math.Round(d, 0) : null;
}
