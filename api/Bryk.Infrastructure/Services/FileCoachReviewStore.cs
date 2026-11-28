using System.Text.Json;
using Bryk.Application.Coach;
using Microsoft.Extensions.Configuration;

namespace Bryk.Infrastructure.Services;

/// <summary>
/// Demo-grade review store: one JSON file per athlete under <c>Coach:StorePath</c> (default
/// <c>%LOCALAPPDATA%\Bryk\coach</c>). Survives API restarts; no migration needed. Swap for a table later.
/// </summary>
public class FileCoachReviewStore(IConfiguration config) : ICoachReviewStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private string Dir => config["Coach:StorePath"] is { Length: > 0 } p
        ? p
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bryk", "coach");

    private string PathFor(Guid athleteId) => Path.Combine(Dir, $"{athleteId:N}.json");

    public async Task<StoredCoachReview?> GetLatestAsync(Guid athleteId, CancellationToken ct = default)
    {
        var path = PathFor(athleteId);
        await Gate.WaitAsync(ct);
        try
        {
            if (!File.Exists(path)) return null;
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<StoredCoachReview>(stream, Json, ct);
        }
        catch (JsonException)
        {
            return null; // a corrupt file just means "no review yet"
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task SaveAsync(Guid athleteId, StoredCoachReview review, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Dir);
        var path = PathFor(athleteId);
        var temp = path + ".tmp";
        await Gate.WaitAsync(ct);
        try
        {
            await using (var stream = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(stream, review, Json, ct);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            Gate.Release();
        }
    }
}
