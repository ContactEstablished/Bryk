namespace Bryk.Application.Connections.Concept2;

public record Concept2Tokens(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);
public record Concept2HeartRate(int? Average, int? Max, int? Min = null, int? Ending = null, int? Recovery = null, int? Rest = null);
public record Concept2Result(long Id, long UserId, string Date, string Type, int? Time, int? Distance, Concept2HeartRate? HeartRate, int? StrokeRate = null);
public record Concept2Status(bool Configured, bool Connected);
public record Concept2Session(Guid Id, DateOnly Date, string Sport, int? Seconds, int? Meters, int? AvgHr, long ResultId, string Start, int? StrokeRate = null)
{
    // Keep the original wire field for existing clients. The PM records the finish time.
    public string EndedAt => Start;
}
public record Concept2Stroke(int? T, int? D, int? P, int? Spm, int? Hr);
public record Concept2Targets(int? Pace, int? Watts, int? Calories, int? StrokeRate, int? HeartRateZone);
public record Concept2Split(int? Time, int? Distance, int? StrokeRate, Concept2HeartRate? HeartRate,
    int? RestTime, int? RestDistance, int? CaloriesTotal, int? WattminutesTotal, Concept2Targets? Targets);
public record Concept2Summary(string? WorkoutType, string? Timezone, string? Comments, bool? Verified, string? Source,
    int? StrokeRate, int? StrokeCount, int? DragFactor, int? CaloriesTotal, int? WattminutesTotal, int? RestTime,
    int? RestDistance, Concept2HeartRate? HeartRate, int? Time, int? Distance, string? Type, string? Date);
public record Concept2Timeline(Concept2Stroke[] Strokes, Concept2Split[] Splits, Concept2Summary? Summary,
    Concept2Targets? Targets, bool IsInterval);
public class Concept2ApiException(int? status = null) : Exception("Concept2 could not complete the request.")
{
    public int? Status { get; } = status;
}

public interface IConcept2Client
{
    bool Configured { get; }
    string Host { get; }
    string AuthorizeUrl(string state);
    Task<Concept2Tokens> ExchangeAsync(string code, CancellationToken ct);
    Task<Concept2Tokens> RefreshAsync(string refreshToken, CancellationToken ct);
    Task<IReadOnlyList<Concept2Result>> ResultsAsync(string token, DateOnly from, DateOnly to, CancellationToken ct);
    Task<Concept2Timeline> TimelineAsync(string token, long resultId, CancellationToken ct);
    Task<byte[]> ExportAsync(string token, long resultId, string format, CancellationToken ct);
}

public interface IConcept2TokenStore
{
    Task<Concept2Tokens?> ReadAsync(Guid athlete, string host, CancellationToken ct);
    Task WriteAsync(Guid athlete, string host, Concept2Tokens tokens, CancellationToken ct);
    void Delete(Guid athlete, string host);
}
