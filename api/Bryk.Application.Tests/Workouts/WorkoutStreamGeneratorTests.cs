using Bryk.Application.Training.Workouts.Streams;
using Bryk.Domain.Entities;
using FluentAssertions;
using Xunit;

namespace Bryk.Application.Tests.Workouts;

public class WorkoutStreamGeneratorTests
{
    private static StreamInput Run(Guid? id = null) => new(
        id ?? Guid.Parse("d5a5bfed-64c4-4ea7-bba8-bd137b440ea7"), Sport.Run, 2160, 7090, 146, 167,
        "Run - intervals", 250m, 255m, 170m, null);

    private static StreamInput Bike() => new(
        Guid.Parse("2a51f524-b55d-4ddf-a170-ef6ce33004e7"), Sport.Bike, 3300, 29227, 143, 166,
        "Bike - long endurance", 250m, null, 165m, null);

    [Fact]
    public void Run_streams_agree_with_the_recorded_totals()
    {
        var r = WorkoutStreamGenerator.Generate(Run());

        var hr = r.Samples.HeartRate!;
        hr.Average().Should().BeApproximately(146, 1.0);
        r.Summary.MaxHr.Should().BeInRange(165, 168);
        r.Samples.Distance[^1].Should().BeApproximately(7090, 40);
        r.Route.Should().NotBeNull();
        r.Samples.Position!.Count.Should().Be(r.Samples.Time.Count);
        r.Splits!.Items.Should().HaveCountGreaterOrEqualTo(7);
        r.IsSimulated.Should().BeTrue();
    }

    [Fact]
    public void Bike_has_power_peaks_that_fall_with_duration()
    {
        var r = WorkoutStreamGenerator.Generate(Bike());

        r.Samples.Power.Should().NotBeNull();
        r.Summary.NormalizedPower.Should().BeGreaterOrEqualTo(r.Summary.AvgPower!.Value);
        var peaks = r.Peaks.Single(p => p.Metric == ZoneMetric.Power).Points;
        peaks.Select(p => p.Value).Should().BeInDescendingOrder();
        r.Samples.Distance[^1].Should().BeApproximately(29227, 100);
    }

    [Fact]
    public void Same_workout_always_draws_the_same()
    {
        var a = WorkoutStreamGenerator.Generate(Run());
        var b = WorkoutStreamGenerator.Generate(Run());
        a.Samples.HeartRate.Should().Equal(b.Samples.HeartRate!);
        a.Route!.Name.Should().Be(b.Route!.Name);
    }

    [Fact]
    public void Strength_has_heart_rate_only()
    {
        var r = WorkoutStreamGenerator.Generate(new StreamInput(
            Guid.NewGuid(), Sport.Strength, 2400, null, 120, 150, "Strength - core", null, null, null, null));
        r.Route.Should().BeNull();
        r.Samples.Speed.Should().BeNull();
        r.Samples.HeartRate.Should().NotBeEmpty();
        r.Splits.Should().BeNull();
    }
}
