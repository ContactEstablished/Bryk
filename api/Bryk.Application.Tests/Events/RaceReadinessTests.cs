using Bryk.Application.Events;
using Bryk.Domain.Entities;
using FluentAssertions;
using Xunit;

namespace Bryk.Application.Tests.Events;

public class RaceReadinessTests
{
    private static Workout W(Sport sport, int? meters, int day = 1) => new()
    {
        Id = Guid.NewGuid(),
        Sport = sport,
        ActualDistanceMeters = meters,
        CompletedDate = new DateOnly(2026, 11, day),
    };

    [Fact]
    public void HalfIronman_UsesRaceDistances_ExceptRunTargetOf18k()
    {
        var legs = RaceReadiness.Legs(Sport.Triathlon, TriathlonDistance.HalfIronman, "Desert Sun 70.3", null);
        legs.Should().Equal((Sport.Swim, 1_900, 1_900), (Sport.Bike, 90_000, 90_000), (Sport.Run, 21_100, 18_000));
    }

    [Fact]
    public void Ironman_CapsBikeAndRunTargets()
    {
        var legs = RaceReadiness.Legs(Sport.Triathlon, TriathlonDistance.Ironman, "IM", null);
        legs.Select(l => l.Target).Should().Equal(3_800, 160_000, 32_000);
    }

    [Fact]
    public void CustomTriathlon_HasNoLegs()
        => RaceReadiness.Legs(Sport.Triathlon, TriathlonDistance.Custom, "Odd one", "2k/60k/15k").Should().BeEmpty();

    [Theory]
    [InlineData("Harbor Half Marathon", 21_100)]
    [InlineData("City Marathon", 42_200)]
    [InlineData("Fall Classic 10K", 10_000)]
    [InlineData("Turkey Trot 5 km", 5_000)]
    [InlineData("Broad Street 10 Miler", 16_093)]
    public void RunDistance_IsReadFromTheName(string name, int meters)
        => RaceReadiness.RunMetersFromName(name).Should().Be(meters);

    [Fact]
    public void RunEvent_WithoutADistanceInTheName_HasNoLegs()
        => RaceReadiness.Legs(Sport.Run, null, "Spring Run", null).Should().BeEmpty();

    [Fact]
    public void Marathon_TargetsA32kLongRun()
        => RaceReadiness.Legs(Sport.Run, null, "City Marathon", null).Should().Equal((Sport.Run, 42_200, 32_000));

    [Fact]
    public void Compute_TakesTheLongestSessionPerSport_AndLeavesReadinessUnclamped()
    {
        var legs = RaceReadiness.Legs(Sport.Triathlon, TriathlonDistance.HalfIronman, "70.3", null);
        var result = RaceReadiness.Compute(legs,
        [
            W(Sport.Swim, 2_750, 3), W(Sport.Swim, 2_000, 5),
            W(Sport.Bike, 81_576, 21), W(Sport.Bike, 60_000, 24),
            W(Sport.Run, 17_129, 22), W(Sport.Run, null, 26), W(Sport.Strength, null),
        ]);

        result[0].LongestMeters.Should().Be(2_750);
        result[0].Readiness.Should().Be(1.447m);
        result[1].Readiness.Should().Be(0.906m);
        result[1].LongestDate.Should().Be(new DateOnly(2026, 11, 21));
        result[2].Readiness.Should().Be(0.952m);
    }

    [Fact]
    public void Compute_NoSessions_GivesNullLongestAndZero()
    {
        var legs = RaceReadiness.Legs(Sport.Triathlon, TriathlonDistance.Sprint, "Sprint", null);
        var result = RaceReadiness.Compute(legs, []);
        result.Should().OnlyContain(l => l.LongestMeters == null && l.Readiness == 0m);
    }
}
