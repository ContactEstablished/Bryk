using Bryk.Application.Common;
using Bryk.Application.Connections.Whoop;
using FluentAssertions;
using Xunit;

namespace Bryk.Application.Tests.Connections;

public class WhoopServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _athleteId = Guid.NewGuid();
    private readonly FakeClient _client = new();
    private readonly FakeTokenStore _store = new();
    private readonly FakeStateStore _states = new();

    private WhoopService Sut() => new(new FakeUser(_athleteId), _client, _store, _states, new FixedClock(Now));

    private static WhoopTokens Tokens(string access, TimeSpan expiresIn) => new(access, "refresh-" + access, Now + expiresIn, "offline read:recovery");

    [Fact]
    public void GetAuthorizeUrl_NotConfigured_Throws()
    {
        _client.Configured = false;

        var act = () => Sut().GetAuthorizeUrl();

        act.Should().Throw<InvalidOperationException>();
        _states.Issued.Should().BeEmpty();
    }

    [Fact]
    public void GetAuthorizeUrl_IssuesStateForCurrentAthlete()
    {
        var url = Sut().GetAuthorizeUrl();

        _states.Issued.Should().ContainSingle().Which.Value.Should().Be(_athleteId);
        url.Should().Be("authorize?state=" + _states.Issued.Single().Key);
    }

    [Fact]
    public async Task Callback_ValidState_ExchangesCodeAndSavesTokensForTheStatesAthlete()
    {
        var otherAthlete = Guid.NewGuid();
        var state = _states.Issue(otherAthlete);

        var result = await Sut().CompleteAuthorizationAsync("the-code", state, null);

        result.Should().Be(new WhoopCallbackResult(true, null));
        _client.ExchangedCodes.Should().Equal("the-code");
        _store.Saved.Should().ContainKey(otherAthlete);
        _store.Saved.Should().NotContainKey(_athleteId);
    }

    [Fact]
    public async Task Callback_UnknownState_IsRejectedWithoutExchanging()
    {
        var result = await Sut().CompleteAuthorizationAsync("the-code", "forged00", null);

        result.Should().Be(new WhoopCallbackResult(false, "invalid_state"));
        _client.ExchangedCodes.Should().BeEmpty();
        _store.Saved.Should().BeEmpty();
    }

    [Fact]
    public async Task Callback_WhoopError_ConsumesStateAndReportsError()
    {
        var state = _states.Issue(_athleteId);

        var result = await Sut().CompleteAuthorizationAsync(null, state, "access_denied");

        result.Should().Be(new WhoopCallbackResult(false, "access_denied"));
        _states.Issued.Should().BeEmpty("a state is single-use even when WHOOP reports an error");
    }

    [Fact]
    public async Task Callback_ExchangeFails_ReportsErrorAndSavesNothing()
    {
        _client.ExchangeFails = true;
        var state = _states.Issue(_athleteId);

        var result = await Sut().CompleteAuthorizationAsync("the-code", state, null);

        result.Should().Be(new WhoopCallbackResult(false, "token_exchange_failed"));
        _store.Saved.Should().BeEmpty();
    }

    [Fact]
    public async Task GetData_NotConnected_Throws()
    {
        var act = () => Sut().GetDataAsync(7);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task GetData_ValidToken_PullsEveryTypeOverTheClampedWindowWithoutRefreshing()
    {
        _store.Saved[_athleteId] = Tokens("a1", TimeSpan.FromHours(1));

        var result = await Sut().GetDataAsync(365);

        result.To.Should().Be(Now);
        result.From.Should().Be(Now.AddDays(-WhoopService.MaxDays));
        _client.Refreshes.Should().Be(0);
        _client.AccessTokensUsed.Should().OnlyContain(t => t == "a1");
        _client.Windows.Should().Equal(Enumerable.Repeat((Now.AddDays(-WhoopService.MaxDays), Now), 4));
        result.Profile!.FirstName.Should().Be("Test");
        result.Cycles.Should().ContainSingle();
    }

    [Fact]
    public async Task GetData_TokenAboutToExpire_RefreshesOnceAndSavesTheRotatedPair()
    {
        _store.Saved[_athleteId] = Tokens("old", TimeSpan.FromSeconds(30));

        await Sut().GetDataAsync(7);

        _client.Refreshes.Should().Be(1);
        _client.RefreshTokensUsed.Should().Equal("refresh-old");
        _store.Saved[_athleteId].AccessToken.Should().Be("new1");
        _client.AccessTokensUsed.Should().OnlyContain(t => t == "new1");
    }

    [Fact]
    public async Task GetData_WhoopRejectsToken_RefreshesAndRetriesOnce()
    {
        _store.Saved[_athleteId] = Tokens("revoked", TimeSpan.FromHours(1));
        _client.RejectedAccessTokens.Add("revoked");

        var result = await Sut().GetDataAsync(7);

        _client.Refreshes.Should().Be(1);
        _store.Saved[_athleteId].AccessToken.Should().Be("new1");
        result.Workouts.Should().ContainSingle();
    }

    [Fact]
    public async Task GetStatus_NotConnected_ReportsConfiguredOnly()
    {
        var status = await Sut().GetStatusAsync();

        status.Configured.Should().BeTrue();
        status.Connected.Should().BeFalse();
        status.AccountName.Should().BeNull();
    }

    [Fact]
    public async Task GetStatus_Connected_ReportsAccountNameAndScope()
    {
        _store.Saved[_athleteId] = Tokens("a1", TimeSpan.FromHours(1));

        var status = await Sut().GetStatusAsync();

        status.Connected.Should().BeTrue();
        status.AccountName.Should().Be("Test Athlete");
        status.Scope.Should().Be("offline read:recovery");
        status.StatusMessage.Should().BeNull();
    }

    [Fact]
    public async Task Disconnect_RevokeFails_StillDeletesLocalTokens()
    {
        _store.Saved[_athleteId] = Tokens("a1", TimeSpan.FromHours(1));
        _client.RevokeFails = true;

        await Sut().DisconnectAsync();

        _store.Saved.Should().NotContainKey(_athleteId);
    }

    // ---- fakes ----

    private sealed class FakeUser(Guid id) : ICurrentUserService
    {
        public Guid GetCurrentAthleteId() => id;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeTokenStore : IWhoopTokenStore
    {
        public Dictionary<Guid, WhoopTokens> Saved { get; } = new();

        public Task<WhoopTokens?> GetAsync(Guid athleteId, CancellationToken ct = default) =>
            Task.FromResult(Saved.TryGetValue(athleteId, out var t) ? t : null);

        public Task SaveAsync(Guid athleteId, WhoopTokens tokens, CancellationToken ct = default)
        {
            Saved[athleteId] = tokens;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid athleteId, CancellationToken ct = default)
        {
            Saved.Remove(athleteId);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeStateStore : IWhoopAuthStateStore
    {
        public Dictionary<string, Guid> Issued { get; } = new();

        public string Issue(Guid athleteId)
        {
            var state = $"st{Issued.Count:000000}";
            Issued[state] = athleteId;
            return state;
        }

        public Guid? Consume(string state) => Issued.Remove(state, out var id) ? id : null;
    }

    private sealed class FakeClient : IWhoopClient
    {
        public bool Configured { get; set; } = true;
        public bool ExchangeFails { get; set; }
        public bool RevokeFails { get; set; }
        public int Refreshes { get; private set; }
        public List<string> ExchangedCodes { get; } = [];
        public List<string> RefreshTokensUsed { get; } = [];
        public List<string> AccessTokensUsed { get; } = [];
        public HashSet<string> RejectedAccessTokens { get; } = [];
        public List<(DateTimeOffset, DateTimeOffset)> Windows { get; } = [];

        public bool IsConfigured => Configured;

        public string BuildAuthorizeUrl(string state) => "authorize?state=" + state;

        public Task<WhoopTokens> ExchangeCodeAsync(string code, CancellationToken ct = default)
        {
            ExchangedCodes.Add(code);
            if (ExchangeFails) throw new WhoopApiException("bad code", 400);
            return Task.FromResult(new WhoopTokens("first", "refresh-first", Now.AddHours(1), "offline"));
        }

        public Task<WhoopTokens> RefreshAsync(string refreshToken, CancellationToken ct = default)
        {
            Refreshes++;
            RefreshTokensUsed.Add(refreshToken);
            return Task.FromResult(new WhoopTokens($"new{Refreshes}", $"refresh-new{Refreshes}", Now.AddHours(1), "offline read:recovery"));
        }

        public Task RevokeAsync(string accessToken, CancellationToken ct = default)
        {
            Use(accessToken);
            if (RevokeFails) throw new WhoopApiException("down", 503);
            return Task.CompletedTask;
        }

        public Task<WhoopProfile> GetProfileAsync(string accessToken, CancellationToken ct = default)
        {
            Use(accessToken);
            return Task.FromResult(new WhoopProfile(1, "t@example.com", "Test", "Athlete"));
        }

        public Task<WhoopBodyMeasurement> GetBodyMeasurementAsync(string accessToken, CancellationToken ct = default)
        {
            Use(accessToken);
            return Task.FromResult(new WhoopBodyMeasurement(1.8m, 75m, 190));
        }

        public Task<IReadOnlyList<WhoopCycle>> GetCyclesAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default) =>
            Collection(accessToken, start, end, new WhoopCycle(1, start, end, "Z", "SCORED", new WhoopCycleScore(10m, 9000m, 60, 150), 8000));

        public Task<IReadOnlyList<WhoopRecovery>> GetRecoveriesAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default) =>
            Collection(accessToken, start, end, new WhoopRecovery(1, Guid.NewGuid(), start, start, "SCORED", new WhoopRecoveryScore(false, 70m, 50m, 60m, 97m, 33m)));

        public Task<IReadOnlyList<WhoopSleep>> GetSleepsAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default) =>
            Collection(accessToken, start, end, new WhoopSleep(Guid.NewGuid(), 1, start, end, "Z", false, "PENDING_SCORE", null));

        public Task<IReadOnlyList<WhoopWorkout>> GetWorkoutsAsync(string accessToken, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default) =>
            Collection(accessToken, start, end, new WhoopWorkout(Guid.NewGuid(), start, end, "Z", "running", "UNSCORABLE", null));

        private Task<IReadOnlyList<T>> Collection<T>(string accessToken, DateTimeOffset start, DateTimeOffset end, T item)
        {
            Use(accessToken);
            Windows.Add((start, end));
            return Task.FromResult<IReadOnlyList<T>>([item]);
        }

        private void Use(string accessToken)
        {
            if (RejectedAccessTokens.Contains(accessToken)) throw new WhoopApiException("rejected", 401);
            AccessTokensUsed.Add(accessToken);
        }
    }
}
