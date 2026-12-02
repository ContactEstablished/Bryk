using System.Globalization;
using System.Text.Json;

namespace Bryk.Application.Coach;

/// <summary>
/// Turns the model's text into a headline, summary and a list of proposals that are safe to show and to
/// apply. The model is treated as untrusted input: anything that doesn't reference a real session in the
/// plan week, lands outside it, or would touch a session twice is dropped. Pure and deterministic.
/// </summary>
public static class CoachProposalParser
{
    public const int MaxProposals = 6;
    private const int MaxEvidenceChips = 3;
    private const int MinDuration = 10;
    private const int MaxDuration = 360;

    public sealed record Result(string Headline, string Summary, IReadOnlyList<CoachProposalDto> Proposals, CoachAnalysisDto? Analysis = null);

    public static Result Parse(string raw, CoachPlanWeekDto week)
    {
        using var doc = ParseJson(raw);
        var root = doc.RootElement;

        var headline = Clip(GetString(root, "headline"), 120);
        var summary = Clip(GetString(root, "summary"), 900);
        if (string.IsNullOrWhiteSpace(headline) && string.IsNullOrWhiteSpace(summary))
        {
            throw new CoachLlmException("The coach reply had no summary.");
        }

        var sessions = week.Sessions.ToDictionary(s => s.Id);
        var used = new HashSet<Guid>();
        var proposals = new List<CoachProposalDto>();

        if (root.TryGetProperty("proposals", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in arr.EnumerateArray())
            {
                if (proposals.Count >= MaxProposals) break;
                if (p.ValueKind != JsonValueKind.Object) continue;

                var proposal = TryBuild(p, week, sessions, used);
                if (proposal is null) continue;

                proposal.Id = $"p{proposals.Count + 1}";
                proposals.Add(proposal);
            }
        }

        return new Result(headline ?? string.Empty, summary ?? string.Empty, proposals, ParseAnalysis(root));
    }

    /// <summary>The prose analysis. Optional: a reply without one still yields a usable review.</summary>
    public static CoachAnalysisDto? ParseAnalysis(JsonElement root)
    {
        if (!root.TryGetProperty("analysis", out var a) || a.ValueKind != JsonValueKind.Object) return null;

        static List<string> Items(JsonElement e, string name) =>
            GetStrings(e, name).Select(x => Clip(x, 400)!).Where(x => x.Length > 0).Take(4).ToList();

        var call = GetString(a, "recoveryCall")?.Trim().ToLowerInvariant().Replace('-', ' ');
        var analysis = new CoachAnalysisDto
        {
            Overview = Clip(GetString(a, "overview"), 1500) ?? string.Empty,
            Strengths = Items(a, "strengths"),
            WorkOn = Items(a, "workOn"),
            RecoveryCall = call is not null && CoachRecoveryCalls.All.Contains(call) ? call : null,
            Recovery = Clip(GetString(a, "recovery"), 800) ?? string.Empty,
            RaceOutlook = Clip(GetString(a, "raceOutlook"), 500) is { Length: > 0 } r ? r : null,
        };
        return analysis.Overview.Length == 0 && analysis.Strengths.Count == 0 && analysis.WorkOn.Count == 0 && analysis.Recovery.Length == 0
            ? null
            : analysis;
    }

    private static CoachProposalDto? TryBuild(
        JsonElement p, CoachPlanWeekDto week, IReadOnlyDictionary<Guid, CoachPlanSessionDto> sessions, HashSet<Guid> used)
    {
        var type = GetString(p, "type")?.Trim().ToLowerInvariant();
        if (type is null || !CoachProposalTypes.All.Contains(type)) return null;

        if (!Guid.TryParse(GetString(p, "plannedWorkoutId"), out var id)) return null;
        if (!sessions.TryGetValue(id, out var session) || used.Contains(id)) return null;

        var proposal = new CoachProposalDto
        {
            Type = type,
            PlannedWorkoutId = id,
            SessionTitle = session.Title,
            Sport = session.Sport,
            Reason = Clip(GetString(p, "reason"), 400) ?? string.Empty,
            Evidence = GetStrings(p, "evidence").Select(e => Clip(e, 40)!).Where(e => e.Length > 0).Take(MaxEvidenceChips).ToList(),
        };

        switch (type)
        {
            case CoachProposalTypes.Move:
            {
                if (!DateOnly.TryParseExact(GetString(p, "newDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var newDate)) return null;
                if (newDate < week.From || newDate > week.To || newDate == session.Date) return null;
                proposal.NewDate = newDate;
                proposal.FromLabel = Day(session.Date);
                proposal.ToLabel = Day(newDate);
                break;
            }
            case CoachProposalTypes.Shorten:
            case CoachProposalTypes.Extend:
            {
                if (session.DurationMinutes is not { } current || current <= 0) return null;
                var newDuration = GetInt(p, "newDurationMinutes");
                if (newDuration is null or < MinDuration or > MaxDuration) return null;
                if (type == CoachProposalTypes.Shorten && newDuration >= current) return null;
                if (type == CoachProposalTypes.Extend && newDuration <= current) return null;
                proposal.NewDurationMinutes = newDuration;
                proposal.FromLabel = $"{current} min";
                proposal.ToLabel = $"{newDuration} min";
                proposal.LoadDelta = Math.Round(session.Load * newDuration.Value / current - session.Load, 0);
                break;
            }
            case CoachProposalTypes.Remove:
                proposal.FromLabel = Day(session.Date);
                proposal.ToLabel = "Rest";
                proposal.LoadDelta = -Math.Round(session.Load, 0);
                break;
            case CoachProposalTypes.Swap:
            {
                if (!Guid.TryParse(GetString(p, "otherWorkoutId"), out var otherId)) return null;
                if (otherId == id || used.Contains(otherId) || !sessions.TryGetValue(otherId, out var other)) return null;
                if (other.Date == session.Date) return null;
                proposal.OtherWorkoutId = otherId;
                proposal.FromLabel = Day(session.Date);
                proposal.ToLabel = Day(other.Date);
                used.Add(otherId);
                break;
            }
        }

        proposal.Title = Clip(GetString(p, "title"), 90) is { Length: > 0 } t ? t : DefaultTitle(proposal);
        used.Add(id);
        return proposal;
    }

    private static string DefaultTitle(CoachProposalDto p) => p.Type switch
    {
        CoachProposalTypes.Move => $"Move {p.SessionTitle} to {p.ToLabel}",
        CoachProposalTypes.Shorten => $"Shorten {p.SessionTitle}",
        CoachProposalTypes.Extend => $"Extend {p.SessionTitle}",
        CoachProposalTypes.Remove => $"Rest instead of {p.SessionTitle}",
        _ => $"Swap {p.FromLabel} and {p.ToLabel}",
    };

    private static string Day(DateOnly d) => d.ToString("ddd", CultureInfo.InvariantCulture);

    private static JsonDocument ParseJson(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) throw new CoachLlmException("The coach returned an empty reply.");
        var start = raw.IndexOf('{');
        var end = raw.LastIndexOf('}');
        if (start < 0 || end <= start) throw new CoachLlmException("The coach reply wasn't JSON.");
        try
        {
            return JsonDocument.Parse(raw[start..(end + 1)], new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException ex)
        {
            throw new CoachLlmException("The coach reply wasn't valid JSON.", ex);
        }
    }

    private static string? GetString(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? GetInt(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)) return (int)Math.Round(d);
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var i)) return i;
        return null;
    }

    private static IEnumerable<string> GetStrings(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!)
            : [];

    private static string? Clip(string? s, int max)
    {
        if (s is null) return null;
        s = s.Trim();
        return s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";
    }
}
