using Bryk.Application.Connections.Whoop;
using Bryk.Domain.Entities;
using FluentAssertions;
using Xunit;

namespace Bryk.Application.Tests.Connections;

public class WhoopMapperTests
{
    private static readonly Guid SleepId = Guid.NewGuid();

    // Fell asleep 23:10 Sat (UTC-5), woke 06:40 Sun: everything belongs to Sunday 2026-11-29.
    private static WhoopDataResponse Night() => new()
    {
        Cycles =
        [
            new WhoopCycle(1, new DateTimeOffset(2026, 11, 29, 4, 10, 0, TimeSpan.Zero), null, "-05:00", "SCORED",
                new WhoopCycleScore(12.34m, 10460m, 68, 171), null),
        ],
        Sleeps =
        [
            new WhoopSleep(SleepId, 1, new DateTimeOffset(2026, 11, 29, 4, 10, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 29, 11, 40, 0, TimeSpan.Zero),
                "-05:00", false, "SCORED",
                new WhoopSleepScore(new WhoopSleepStageSummary(27_000_000, 1_800_000, 0, 12_600_000, 5_400_000, 7_200_000, 4, 9), 14.8m, 91.6m, 80m, 93m)),
            new WhoopSleep(Guid.NewGuid(), 1, new DateTimeOffset(2026, 11, 29, 19, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 29, 19, 30, 0, TimeSpan.Zero),
                "-05:00", true, "SCORED", null),
        ],
        Recoveries =
        [
            new WhoopRecovery(1, SleepId, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "SCORED",
                new WhoopRecoveryScore(false, 67.4m, 48.6m, 71.2m, 97m, 33.4m)),
        ],
    };

    [Fact]
    public void BuildDays_FoldsCycleSleepAndRecoveryIntoTheWakeDay()
    {
        var days = WhoopMapper.BuildDays(Night());

        days.Should().ContainSingle();
        var d = days[0];
        d.Date.Should().Be(new DateOnly(2026, 11, 29));
        d.RecoveryScore.Should().Be(67);
        d.RestingHr.Should().Be(49);
        d.SkinTempCelsius.Should().Be(33.4m);
        d.HrvMs.Should().Be(71);
        d.SleepHours.Should().Be(7.0m); // light + deep + REM, awake excluded
        d.SleepScore.Should().Be(92);
        d.CaloriesBurned.Should().Be(2500); // 10460 kJ / 4.184
        d.DayStrain.Should().Be(12.3m);
        d.AvgHr.Should().Be(68);
    }

    [Fact]
    public void BuildDays_SkipsUnscoredAndCalibratingRecords()
    {
        var data = Night();
        data.Recoveries = [data.Recoveries[0] with { Score = data.Recoveries[0].Score! with { UserCalibrating = true } }];
        data.Cycles = [data.Cycles[0] with { ScoreState = "PENDING_SCORE" }];

        var d = WhoopMapper.BuildDays(data).Single();

        d.RecoveryScore.Should().BeNull();
        d.RestingHr.Should().BeNull();
        d.CaloriesBurned.Should().BeNull();
        d.SleepHours.Should().Be(7.0m);
    }

    [Fact]
    public void ApplyTo_OnlyOverwritesMeasuredFields_AndKeepsManualOnes()
    {
        var row = new DailyWellness { RestingHr = 55, Soreness = 4, WeightKg = 72.5m, Notes = "legs heavy", SleepHours = 6 };
        var day = new WhoopImportedDay { RestingHr = 49, SleepHours = 7.0m };

        WhoopMapper.ApplyTo(day, row).Should().BeTrue();

        row.RestingHr.Should().Be(49);
        row.SleepHours.Should().Be(7.0m);
        row.Soreness.Should().Be(4);
        row.WeightKg.Should().Be(72.5m);
        row.Notes.Should().Be("legs heavy");
        WhoopMapper.ApplyTo(day, row).Should().BeFalse("nothing changed the second time");
    }

    [Fact]
    public void ApplyTo_PreservesDayStrainUntilAnotherScoreArrives()
    {
        var row = new DailyWellness { WhoopDayStrain = 12.3m };
        WhoopMapper.ApplyTo(new WhoopImportedDay(), row).Should().BeFalse();
        row.WhoopDayStrain.Should().Be(12.3m);
        var zero = new WhoopImportedDay { DayStrain = 0m };
        WhoopMapper.ApplyTo(zero, row).Should().BeTrue();
        row.WhoopDayStrain.Should().Be(0m);
        WhoopMapper.ApplyTo(zero, row).Should().BeFalse();
    }

    [Theory]
    [InlineData("running", Sport.Run)]
    [InlineData("Trail Running", Sport.Run)]
    [InlineData("cycling", Sport.Bike)]
    [InlineData("spin", Sport.Bike)]
    [InlineData("mountain-biking", Sport.Bike)]
    [InlineData("swimming", Sport.Swim)]
    [InlineData("weightlifting", Sport.Strength)]
    [InlineData("functional-fitness", Sport.Strength)]
    [InlineData("triathlon", Sport.Triathlon)]
    [InlineData("walking", Sport.Walking)]
    [InlineData("weighted walking", Sport.Walking)]
    [InlineData("yoga", Sport.Yoga)]
    [InlineData("hot-yoga", Sport.Yoga)]
    [InlineData("Pilates", Sport.Pilates)]
    [InlineData("golf", null)]
    [InlineData(null, null)]
    public void MapSport_MapsWhoopSportNames(string? name, Sport? expected) =>
        WhoopMapper.MapSport(name).Should().Be(expected);

    [Fact]
    public void LocalDate_UsesTheRecordsOwnOffset()
    {
        var instant = new DateTimeOffset(2026, 11, 30, 2, 30, 0, TimeSpan.Zero);
        WhoopMapper.LocalDate(instant, "-05:00").Should().Be(new DateOnly(2026, 11, 29));
        WhoopMapper.LocalDate(instant, "+05:30").Should().Be(new DateOnly(2026, 11, 30));
        WhoopMapper.LocalDate(instant, null).Should().Be(new DateOnly(2026, 11, 30));
    }

    [Fact]
    public void WorkoutNotes_CarryTheReSyncMarker()
    {
        var id = Guid.NewGuid();
        var w = new WhoopWorkout(id, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, "running", "SCORED",
            new WhoopWorkoutScore(9.84m, 150, 175, 2000, 100, 10000, 50, 0, null));

        WhoopMapper.WorkoutNotes(w).Should().Contain("strain 9.8").And.Contain(WhoopMapper.WorkoutMarker(id));
    }
}
