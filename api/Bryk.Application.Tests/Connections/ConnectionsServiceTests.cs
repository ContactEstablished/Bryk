using Bryk.Application.ActivityFiles;
using Bryk.Application.Common;
using Bryk.Application.Connections;
using Bryk.Application.Exceptions;
using Bryk.Domain.Entities;
using Bryk.Domain.Interfaces;
using FluentAssertions;
using Xunit;

namespace Bryk.Application.Tests.Connections;

public class ConnectionsServiceTests : IDisposable
{
    private static readonly Guid AthleteId = Guid.NewGuid();
    private readonly string _tmp = Path.Combine(Path.GetTempPath(), "bryk-conn-tests", Guid.NewGuid().ToString("N"));

    public ConnectionsServiceTests() => Directory.CreateDirectory(_tmp);

    public void Dispose()
    {
        if (Directory.Exists(_tmp)) Directory.Delete(_tmp, recursive: true);
    }

    private string FitFile(string id)
    {
        var path = Path.Combine(_tmp, $"{id}.fit");
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }

    [Fact]
    public async Task Get_ReportsGarminLiveAndEveryOtherProviderComingSoon()
    {
        var files = new FakeFileRepo();
        files.Committed.Add(new ActivityFile { FileName = "garmin-1.fit", UploadedAt = new DateTime(2026, 11, 27, 8, 0, 0), ParsedWorkoutId = Guid.NewGuid() });
        var sut = new ConnectionsService(new FakeUser(), new FakeGarmin { Status = new(true, "Matt", null) }, new FakeImport(), files);

        var result = await sut.GetAsync();

        var garmin = result.Providers.Single(p => p.Key == "garmin");
        garmin.Status.Should().Be("connected");
        garmin.AccountName.Should().Be("Matt");
        garmin.ImportedActivities.Should().Be(1);
        garmin.LastSyncedAtUtc.Should().Be(new DateTime(2026, 11, 27, 8, 0, 0));
        result.Providers.Single(p => p.Key == "concept2").Status.Should().Be("available");
        result.Providers.Where(p => p.Key is not ("garmin" or "concept2")).Should().OnlyContain(p => p.Status == "coming_soon");
        result.Providers.Select(p => p.Key).Should().Contain(["strava", "whoop", "coros", "amazfit", "apple-health", "trainingpeaks"]);
    }

    [Fact]
    public async Task Get_GarminNotSignedIn_IsAvailable()
    {
        var sut = new ConnectionsService(new FakeUser(), new FakeGarmin(), new FakeImport(), new FakeFileRepo());

        var result = await sut.GetAsync();

        result.Providers.Single(p => p.Key == "garmin").Status.Should().Be("available");
    }

    [Fact]
    public async Task Sync_ImportsNew_SkipsAlreadyImported_AndAutoLinksSameDaySameSportPlan()
    {
        var plannedId = Guid.NewGuid();
        var files = new FakeFileRepo();
        files.Committed.Add(new ActivityFile { FileName = "garmin-100.fit", UploadedAt = DateTime.UtcNow, ParsedWorkoutId = Guid.NewGuid() });
        var import = new FakeImport
        {
            Candidates =
            [
                new MatchCandidateDto { PlannedWorkoutId = Guid.NewGuid(), Sport = Sport.Bike, DayOffset = 0, Title = "Bike" },
                new MatchCandidateDto { PlannedWorkoutId = plannedId, Sport = Sport.Run, DayOffset = 0, Title = "Run — easy", PlannedLoad = 40 },
            ],
        };
        var garmin = new FakeGarmin
        {
            Activities =
            [
                new("100", "Old ride", "cycling", "2026-11-25 07:00:00", FitFile("100"), null),
                new("200", "Easy run", "running", "2026-11-27 07:00:00", FitFile("200"), null),
                new("300", "Yoga", "yoga", "2026-11-27 18:00:00", null, "download failed"),
            ],
        };
        var sut = new ConnectionsService(new FakeUser(), garmin, import, files);

        var result = await sut.SyncGarminAsync(7);

        result.Imported.Should().Be(1);
        result.Skipped.Should().Be(1);
        result.Failed.Should().Be(1);
        import.Uploaded.Should().ContainSingle().Which.Should().Be("garmin-200.fit");
        import.CommittedWith.Should().ContainSingle().Which.Should().Be(plannedId);
        result.Activities.Single(a => a.ExternalId == "200").MatchedPlannedWorkout.Should().BeTrue();
    }

    [Fact]
    public async Task Sync_UnparseableFile_IsReportedNotThrown()
    {
        var import = new FakeImport { ThrowOnUpload = true };
        var garmin = new FakeGarmin { Activities = [new("1", "Strength", "strength_training", "2026-11-27 07:00:00", FitFile("1"), null)] };
        var sut = new ConnectionsService(new FakeUser(), garmin, import, new FakeFileRepo());

        var result = await sut.SyncGarminAsync(7);

        result.Failed.Should().Be(1);
        result.Activities.Single().Message.Should().Contain("unsupported");
    }

    [Fact]
    public async Task Sync_NotConnected_Throws409()
    {
        var sut = new ConnectionsService(new FakeUser(), new FakeGarmin { FetchError = "not_connected" }, new FakeImport(), new FakeFileRepo());

        var act = () => sut.SyncGarminAsync(7);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private sealed class FakeUser : ICurrentUserService
    {
        public Guid GetCurrentAthleteId() => AthleteId;
    }

    private sealed class FakeGarmin : IGarminBridge
    {
        public GarminStatus Status { get; init; } = new(false, null, null);
        public List<GarminFetchedActivity> Activities { get; init; } = [];
        public string? FetchError { get; init; }

        public Task DisconnectAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<GarminStatus> GetStatusAsync(CancellationToken ct = default) => Task.FromResult(Status);

        public Task<GarminFetchResult> FetchAsync(int days, string outputDirectory, CancellationToken ct = default) =>
            Task.FromResult(new GarminFetchResult(new DateOnly(2026, 11, 21), new DateOnly(2026, 11, 28), Activities, FetchError));
    }

    private sealed class FakeImport : IActivityFileService
    {
        public List<MatchCandidateDto> Candidates { get; init; } = [];
        public bool ThrowOnUpload { get; init; }
        public List<string> Uploaded { get; } = [];
        public List<Guid?> CommittedWith { get; } = [];

        public Task<ActivityFileUploadResponse> UploadAsync(ActivityFileUploadRequest request, CancellationToken ct = default)
        {
            if (ThrowOnUpload) throw new ValidationException(["File: unsupported sport."]);
            Uploaded.Add(request.FileName);
            return Task.FromResult(new ActivityFileUploadResponse
            {
                Id = Guid.NewGuid(),
                FileName = request.FileName,
                Parsed = new ParsedActivityDto { Sport = Sport.Run },
                MatchCandidates = Candidates,
            });
        }

        public Task<ActivityFileCommitResponse> CommitAsync(Guid id, CommitActivityFileRequest request, CancellationToken ct = default)
        {
            CommittedWith.Add(request.PlannedWorkoutId);
            return Task.FromResult(new ActivityFileCommitResponse { WorkoutId = Guid.NewGuid(), PlannedWorkoutId = request.PlannedWorkoutId });
        }

        public Task DiscardAsync(Guid id, CancellationToken ct = default) => Task.CompletedTask;

        public Task<ActivityFileSourceResponse?> GetSourceForWorkoutAsync(Guid workoutId, CancellationToken ct = default) =>
            Task.FromResult<ActivityFileSourceResponse?>(null);
    }

    private sealed class FakeFileRepo : IActivityFileRepository
    {
        public List<ActivityFile> Committed { get; } = [];

        public Task<IReadOnlyList<ActivityFile>> GetCommittedByFileNamePrefixAsync(Guid athleteId, string fileNamePrefix, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ActivityFile>>(Committed.Where(f => f.FileName.StartsWith(fileNamePrefix)).ToList());

        public Task AddAsync(ActivityFile file, CancellationToken ct = default) => Task.CompletedTask;
        public Task<ActivityFile?> GetByIdTrackedAsync(Guid id, CancellationToken ct = default) => Task.FromResult<ActivityFile?>(null);
        public Task<IReadOnlyList<ActivityFile>> GetByParsedWorkoutIdsAsync(Guid athleteId, IEnumerable<Guid> workoutIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ActivityFile>>([]);
        public void Delete(ActivityFile file) { }
    }
}
