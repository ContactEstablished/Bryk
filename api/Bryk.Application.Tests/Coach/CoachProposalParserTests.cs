using Bryk.Application.Coach;
using Bryk.Domain.Entities;
using FluentAssertions;
using Xunit;

namespace Bryk.Application.Tests.Coach;

public class CoachProposalParserTests
{
    private static readonly Guid Intervals = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid LongRun = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid Swim = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000003");

    // Week of Mon 2026-11-30 → Sun 2026-12-06.
    private static CoachPlanWeekDto Week() => new()
    {
        From = new DateOnly(2026, 11, 30),
        To = new DateOnly(2026, 12, 6),
        Sessions =
        [
            new() { Id = Intervals, Date = new DateOnly(2026, 12, 3), Sport = Sport.Run, Title = "Run intervals", DurationMinutes = 60, Load = 80 },
            new() { Id = Swim, Date = new DateOnly(2026, 12, 4), Sport = Sport.Swim, Title = "Easy swim", DurationMinutes = 45, Load = 40 },
            new() { Id = LongRun, Date = new DateOnly(2026, 12, 6), Sport = Sport.Run, Title = "Long run", DurationMinutes = 75, Load = 90 },
        ],
    };

    private static string Reply(string proposals) =>
        $$"""{"headline":"Solid week","summary":"You hit 5 of 6 sessions.","proposals":[{{proposals}}]}""";

    [Fact]
    public void Move_WithinWeek_IsKeptWithDayLabels()
    {
        var raw = Reply($$"""{"type":"move","plannedWorkoutId":"{{Intervals}}","newDate":"2026-12-04","title":"Move intervals to Friday","reason":"HRV is down.","evidence":["HRV -5 ms","Sleep 6.2 h"]}""");

        var result = CoachProposalParser.Parse(raw, Week());

        result.Headline.Should().Be("Solid week");
        var p = result.Proposals.Should().ContainSingle().Subject;
        p.Id.Should().Be("p1");
        p.NewDate.Should().Be(new DateOnly(2026, 12, 4));
        p.FromLabel.Should().Be("Thu");
        p.ToLabel.Should().Be("Fri");
        p.Evidence.Should().Equal("HRV -5 ms", "Sleep 6.2 h");
        p.LoadDelta.Should().Be(0);
    }

    [Fact]
    public void Shorten_ScalesLoadDeltaByDuration()
    {
        var raw = Reply($$"""{"type":"shorten","plannedWorkoutId":"{{LongRun}}","newDurationMinutes":60,"reason":"x"}""");

        var p = CoachProposalParser.Parse(raw, Week()).Proposals.Single();

        p.FromLabel.Should().Be("75 min");
        p.ToLabel.Should().Be("60 min");
        p.LoadDelta.Should().Be(-18); // 90 * 60/75 = 72
        p.Title.Should().Be("Shorten Long run");
    }

    [Theory]
    [InlineData("""{"type":"move","plannedWorkoutId":"aaaaaaaa-0000-0000-0000-000000000001","newDate":"2026-12-09"}""")] // outside week
    [InlineData("""{"type":"move","plannedWorkoutId":"aaaaaaaa-0000-0000-0000-000000000001","newDate":"2026-12-03"}""")] // same day
    [InlineData("""{"type":"move","plannedWorkoutId":"bbbbbbbb-0000-0000-0000-000000000001","newDate":"2026-12-04"}""")] // unknown id
    [InlineData("""{"type":"shorten","plannedWorkoutId":"aaaaaaaa-0000-0000-0000-000000000002","newDurationMinutes":90}""")] // not shorter
    [InlineData("""{"type":"extend","plannedWorkoutId":"aaaaaaaa-0000-0000-0000-000000000002","newDurationMinutes":60}""")] // not longer
    [InlineData("""{"type":"delete","plannedWorkoutId":"aaaaaaaa-0000-0000-0000-000000000002"}""")] // unknown type
    [InlineData("""{"type":"swap","plannedWorkoutId":"aaaaaaaa-0000-0000-0000-000000000002","otherWorkoutId":"aaaaaaaa-0000-0000-0000-000000000002"}""")] // swap with self
    public void InvalidProposals_AreDropped(string proposal)
    {
        CoachProposalParser.Parse(Reply(proposal), Week()).Proposals.Should().BeEmpty();
    }

    [Fact]
    public void SameSessionTwice_KeepsOnlyTheFirst_AndSwapClaimsBoth()
    {
        var raw = Reply($$"""
            {"type":"swap","plannedWorkoutId":"{{Intervals}}","otherWorkoutId":"{{Swim}}"},
            {"type":"remove","plannedWorkoutId":"{{Swim}}"},
            {"type":"shorten","plannedWorkoutId":"{{Intervals}}","newDurationMinutes":45},
            {"type":"remove","plannedWorkoutId":"{{LongRun}}"}
            """);

        var proposals = CoachProposalParser.Parse(raw, Week()).Proposals;

        proposals.Select(p => p.Type).Should().Equal("swap", "remove");
        proposals.Select(p => p.Id).Should().Equal("p1", "p2");
        proposals[1].PlannedWorkoutId.Should().Be(LongRun);
        proposals[1].LoadDelta.Should().Be(-90);
        proposals[1].ToLabel.Should().Be("Rest");
    }

    [Fact]
    public void ToleratesCodeFencesAroundTheJson()
    {
        var raw = "```json\n" + Reply("") + "\n```";

        var result = CoachProposalParser.Parse(raw, Week());

        result.Summary.Should().Be("You hit 5 of 6 sessions.");
        result.Proposals.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("Sorry, I can't help with that.")]
    [InlineData("{\"proposals\":[]}")]
    public void UnusableReply_Throws(string raw)
    {
        var act = () => CoachProposalParser.Parse(raw, Week());
        act.Should().Throw<CoachLlmException>();
    }

    [Fact]
    public void CapsAtSixProposals()
    {
        var week = Week();
        week.Sessions = Enumerable.Range(1, 10).Select(i => new CoachPlanSessionDto
        {
            Id = Guid.NewGuid(), Date = week.From, Sport = Sport.Run, Title = $"S{i}", DurationMinutes = 30, Load = 10,
        }).ToList();
        var raw = Reply(string.Join(",", week.Sessions.Select(s => $$"""{"type":"remove","plannedWorkoutId":"{{s.Id}}"}""")));

        CoachProposalParser.Parse(raw, week).Proposals.Should().HaveCount(CoachProposalParser.MaxProposals);
    }

    [Fact]
    public void Analysis_IsParsed_AndAnUnknownRecoveryCallIsDropped()
    {
        var raw = """
            {"headline":"h","summary":"s","proposals":[],
             "analysis":{"overview":"You hit 5 of 6.","strengths":["Long rides are landing."," "],"workOn":["Swim more."],
                         "recoveryCall":"Ease-off","recovery":"Take Monday easy.","raceOutlook":""}}
            """;

        var a = CoachProposalParser.Parse(raw, Week()).Analysis!;

        a.Overview.Should().Be("You hit 5 of 6.");
        a.Strengths.Should().Equal("Long rides are landing.");
        a.WorkOn.Should().Equal("Swim more.");
        a.RecoveryCall.Should().Be("ease off");
        a.Recovery.Should().Be("Take Monday easy.");
        a.RaceOutlook.Should().BeNull();

        CoachProposalParser.Parse(raw.Replace("Ease-off", "sprint"), Week()).Analysis!.RecoveryCall.Should().BeNull();
    }

    [Fact]
    public void Analysis_IsOptional()
    {
        CoachProposalParser.Parse(Reply(""), Week()).Analysis.Should().BeNull();
    }
}

public class CoachWindowsTests
{
    [Fact]
    public void Midweek_EvidenceIsWeekToDate_AndPlanIsNextWeek()
    {
        var (rf, rt, pf, pt) = CoachService.Windows(new DateOnly(2026, 11, 28)); // Saturday

        rf.Should().Be(new DateOnly(2026, 11, 23));
        rt.Should().Be(new DateOnly(2026, 11, 28));
        pf.Should().Be(new DateOnly(2026, 11, 30));
        pt.Should().Be(new DateOnly(2026, 12, 6));
    }

    [Fact]
    public void Monday_EvidenceIsLastWeek_AndPlanStartsToday()
    {
        var (rf, rt, pf, pt) = CoachService.Windows(new DateOnly(2026, 11, 30));

        rf.Should().Be(new DateOnly(2026, 11, 23));
        rt.Should().Be(new DateOnly(2026, 11, 29));
        pf.Should().Be(new DateOnly(2026, 11, 30));
        pt.Should().Be(new DateOnly(2026, 12, 6));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0.7, "low")]
    [InlineData(1.0, "sweet-spot")]
    [InlineData(1.4, "caution")]
    [InlineData(1.6, "high")]
    public void AcwrBands(double? acwr, string? band)
    {
        CoachService.AcwrBand(acwr is null ? null : (decimal)acwr).Should().Be(band);
    }
}
