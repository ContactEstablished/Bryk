using Bryk.Application.ActivityFiles;
using Bryk.Application.Common;
using Bryk.Domain.Interfaces;

namespace Bryk.Application.Connections;

/// <summary>
/// Connections page backend. Garmin is live (via <see cref="IGarminBridge"/>); every other provider is a
/// catalogue entry shown as "coming soon". Garmin imports are ordinary activity files named
/// <c>garmin-{activityId}.fit</c>, so dedup, "last synced" and the imported count are all derived from
/// committed <c>ActivityFile</c> rows — no extra table.
/// </summary>
public class ConnectionsService(
    ICurrentUserService currentUser,
    IGarminBridge garmin,
    IActivityFileService activityFiles,
    IActivityFileRepository fileRepo) : IConnectionsService
{
    public const string GarminFilePrefix = "garmin-";

    private static readonly ConnectionProviderResponse[] Catalogue =
    [
        new() { Key = "garmin", Name = "Garmin Connect", Category = "Device", Description = "Watches and bike computers. Activities sync with full heart-rate, power and pace streams.", DataTypes = ["Activities", "Heart rate", "Power", "Sleep", "HRV"] },
        new() { Key = "concept2", Name = "Concept2 Logbook", Category = "Device", Status = "available", Description = "Import rowing, SkiErg and BikeErg workouts from your Logbook.", DataTypes = ["Workouts", "Distance", "Heart rate"] },
        new() { Key = "strava", Name = "Strava", Category = "Platform", Description = "Pull activities recorded on any device that uploads to Strava.", DataTypes = ["Activities"] },
        new() { Key = "apple-health", Name = "Apple Health", Category = "Health", Description = "Apple Watch workouts plus sleep, resting heart rate and weight via the Bryk iOS app.", DataTypes = ["Activities", "Sleep", "Resting HR", "Weight"] },
        new() { Key = "whoop", Name = "WHOOP", Category = "Recovery", Description = "Recovery, strain and sleep to drive readiness and daily load decisions.", DataTypes = ["Recovery", "HRV", "Sleep", "Strain"] },
        new() { Key = "coros", Name = "COROS", Category = "Device", Description = "COROS watches: activities and training-load data.", DataTypes = ["Activities", "Heart rate", "Sleep"] },
        new() { Key = "amazfit", Name = "Amazfit (Zepp)", Category = "Device", Description = "Amazfit watches through Zepp: activities, sleep and heart rate.", DataTypes = ["Activities", "Sleep", "Heart rate"] },
        new() { Key = "trainingpeaks", Name = "TrainingPeaks", Category = "Platform", Description = "Import your plan history and push Bryk workouts to your TrainingPeaks calendar.", DataTypes = ["Planned workouts", "Activities"] },
        new() { Key = "polar", Name = "Polar", Category = "Device", Description = "Polar watches and sensors via Polar AccessLink.", DataTypes = ["Activities", "Sleep", "HRV"] },
        new() { Key = "suunto", Name = "Suunto", Category = "Device", Description = "Suunto watches: activities and route data.", DataTypes = ["Activities"] },
        new() { Key = "wahoo", Name = "Wahoo", Category = "Device", Description = "ELEMNT bike computers and KICKR trainers; send structured workouts to the head unit.", DataTypes = ["Activities", "Power", "Workouts out"] },
        new() { Key = "zwift", Name = "Zwift", Category = "Platform", Description = "Indoor rides and runs, plus Bryk structured workouts exported to Zwift.", DataTypes = ["Activities", "Workouts out"] },
        new() { Key = "oura", Name = "Oura", Category = "Recovery", Description = "Ring-based sleep, readiness and HRV.", DataTypes = ["Sleep", "HRV", "Readiness"] },
    ];

    public Task DisconnectGarminAsync(CancellationToken ct = default) => garmin.DisconnectAsync(ct);

    public async Task<ConnectionsResponse> GetAsync(CancellationToken ct = default)
    {
        var athleteId = currentUser.GetCurrentAthleteId();
        var providers = Catalogue.Select(Clone).ToList();

        var garminCard = providers.First(p => p.Key == "garmin");
        var status = await garmin.GetStatusAsync(ct);
        garminCard.Status = status.Connected ? "connected" : "available";
        garminCard.AccountName = status.DisplayName;
        garminCard.StatusMessage = status.Error;

        var imported = await fileRepo.GetCommittedByFileNamePrefixAsync(athleteId, GarminFilePrefix, ct);
        garminCard.ImportedActivities = imported.Count;
        garminCard.LastSyncedAtUtc = imported.Count > 0 ? imported.Max(f => f.UploadedAt) : null;

        return new ConnectionsResponse { Providers = providers };
    }

    public async Task<ConnectionSyncResponse> SyncGarminAsync(int days, CancellationToken ct = default)
    {
        days = Math.Clamp(days, 1, 30);
        var athleteId = currentUser.GetCurrentAthleteId();

        var workDir = Path.Combine(Path.GetTempPath(), "bryk-garmin", Guid.NewGuid().ToString("N"));
        try
        {
            var fetched = await garmin.FetchAsync(days, workDir, ct);
            if (fetched.Error == "not_connected")
            {
                throw new InvalidOperationException("Garmin is not connected. Run scripts/garmin/Connect-Garmin.ps1 to sign in.");
            }

            var already = (await fileRepo.GetCommittedByFileNamePrefixAsync(athleteId, GarminFilePrefix, ct))
                .Select(f => f.FileName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var results = new List<SyncedActivityResponse>();
            // Oldest first so the calendar fills in chronological order.
            foreach (var a in fetched.Activities.OrderBy(a => a.StartTimeLocal))
            {
                var fileName = $"{GarminFilePrefix}{a.ActivityId}.fit";
                var result = new SyncedActivityResponse
                {
                    ExternalId = a.ActivityId,
                    Name = a.Name,
                    Type = a.Type,
                    StartTimeLocal = a.StartTimeLocal,
                };
                results.Add(result);

                if (already.Contains(fileName))
                {
                    result.Outcome = "skipped";
                    result.Message = "Already in Bryk";
                    continue;
                }

                if (a.FilePath is null || !File.Exists(a.FilePath))
                {
                    result.Outcome = "failed";
                    result.Message = a.Error ?? "Download failed";
                    continue;
                }

                try
                {
                    var upload = await activityFiles.UploadAsync(new ActivityFileUploadRequest
                    {
                        FileName = fileName,
                        Content = await File.ReadAllBytesAsync(a.FilePath, ct),
                    }, ct);

                    var match = upload.MatchCandidates
                        .Where(c => c.Sport == upload.Parsed.Sport && c.DayOffset == 0)
                        .OrderByDescending(c => c.PlannedLoad ?? 0)
                        .FirstOrDefault();

                    var commit = await activityFiles.CommitAsync(upload.Id, new CommitActivityFileRequest
                    {
                        PlannedWorkoutId = match?.PlannedWorkoutId,
                    }, ct);

                    result.Outcome = "imported";
                    result.WorkoutId = commit.WorkoutId;
                    result.MatchedPlannedWorkout = commit.PlannedWorkoutId is not null;
                    result.Message = match is not null ? $"Matched to \"{match.Title}\"" : "Imported as unplanned";
                }
                catch (Exceptions.ValidationException ex)
                {
                    result.Outcome = "failed";
                    result.Message = string.Join(" ", ex.Errors);
                }
                catch (InvalidOperationException ex)
                {
                    result.Outcome = "failed";
                    result.Message = ex.Message;
                }
            }

            return new ConnectionSyncResponse
            {
                Provider = "garmin",
                From = fetched.From,
                To = fetched.To,
                Imported = results.Count(r => r.Outcome == "imported"),
                Skipped = results.Count(r => r.Outcome == "skipped"),
                Failed = results.Count(r => r.Outcome == "failed"),
                Activities = results,
            };
        }
        finally
        {
            try { if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true); } catch (IOException) { }
        }
    }

    private static ConnectionProviderResponse Clone(ConnectionProviderResponse p) => new()
    {
        Key = p.Key,
        Name = p.Name,
        Category = p.Category,
        Description = p.Description,
        DataTypes = p.DataTypes,
        Status = p.Status,
    };
}
