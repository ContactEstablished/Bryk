using System.Net;
using System.Text;
using Bryk.Application.Connections.Whoop;
using Bryk.Infrastructure.Services.Whoop;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Bryk.API.Tests.Connections;

/// <summary>WHOOP client, token store and state store against a fake HTTP handler; no network.</summary>
public class WhoopInfrastructureTests : IDisposable
{
    private const string RedirectUri = "https://localhost:60129/api/v1/connections/whoop/callback";
    private readonly string _tokenDir = Path.Combine(Path.GetTempPath(), "bryk-whoop-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_tokenDir)) Directory.Delete(_tokenDir, recursive: true);
    }

    private IConfiguration Config(bool configured = true) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Whoop:ClientId"] = configured ? "client-id" : null,
            ["Whoop:ClientSecret"] = configured ? "client-secret" : null,
            ["Whoop:RedirectUri"] = RedirectUri,
            ["Whoop:TokenDirectory"] = _tokenDir,
        })
        .Build();

    private static (WhoopClient Client, FakeHandler Handler) Client(IConfiguration config, params Func<HttpRequestMessage, HttpResponseMessage>[] responses)
    {
        var handler = new FakeHandler(responses);
        return (new WhoopClient(new HttpClient(handler), config), handler);
    }

    private static HttpResponseMessage JsonResponse(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public void BuildAuthorizeUrl_HasCodeFlowScopesStateAndEncodedRedirect()
    {
        var (client, _) = Client(Config());

        var url = client.BuildAuthorizeUrl("abcd1234");

        url.Should().StartWith("https://api.prod.whoop.com/oauth/oauth2/auth?response_type=code&client_id=client-id");
        url.Should().Contain("&redirect_uri=" + Uri.EscapeDataString(RedirectUri));
        url.Should().Contain("&scope=offline%20read%3Aprofile%20read%3Abody_measurement%20read%3Acycles%20read%3Arecovery%20read%3Asleep%20read%3Aworkout");
        url.Should().EndWith("&state=abcd1234");
    }

    [Fact]
    public void Unconfigured_IsReportedAndCannotBuildAUrl()
    {
        var (client, _) = Client(Config(configured: false));

        client.IsConfigured.Should().BeFalse();
        client.Invoking(c => c.BuildAuthorizeUrl("abcd1234")).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task ExchangeCode_PostsFormWithClientCredentialsInBody_AndReadsTokens()
    {
        var (client, handler) = Client(Config(), _ => JsonResponse(
            """{"access_token":"at","refresh_token":"rt","expires_in":3600,"scope":"offline read:sleep","token_type":"bearer"}"""));

        var tokens = await client.ExchangeCodeAsync("the-code");

        tokens.AccessToken.Should().Be("at");
        tokens.RefreshToken.Should().Be("rt");
        tokens.Scope.Should().Be("offline read:sleep");
        tokens.ExpiresAtUtc.Should().BeCloseTo(DateTimeOffset.UtcNow.AddHours(1), TimeSpan.FromMinutes(1));

        var request = handler.Requests.Single();
        request.Method.Should().Be(HttpMethod.Post);
        request.Url.Should().Be(WhoopClient.TokenEndpoint);
        request.ContentType.Should().Be("application/x-www-form-urlencoded");
        request.Body.Should().Be($"grant_type=authorization_code&code=the-code&redirect_uri={Uri.EscapeDataString(RedirectUri)}&client_id=client-id&client_secret=client-secret");
        request.Authorization.Should().BeNull();
    }

    [Fact]
    public async Task Refresh_SendsOfflineScope()
    {
        var (client, handler) = Client(Config(), _ => JsonResponse("""{"access_token":"at2","refresh_token":"rt2","expires_in":3600}"""));

        var tokens = await client.RefreshAsync("rt1");

        tokens.RefreshToken.Should().Be("rt2");
        handler.Requests.Single().Body.Should().Be("grant_type=refresh_token&refresh_token=rt1&client_id=client-id&client_secret=client-secret&scope=offline");
    }

    [Fact]
    public async Task TokenResponseWithoutRefreshToken_Throws()
    {
        var (client, _) = Client(Config(), _ => JsonResponse("""{"access_token":"at","expires_in":3600}"""));

        var act = () => client.ExchangeCodeAsync("the-code");

        (await act.Should().ThrowAsync<WhoopApiException>()).WithMessage("*offline*");
    }

    [Fact]
    public async Task Collections_FollowNextTokenAndParseSnakeCase()
    {
        var (client, handler) = Client(Config(),
            _ => JsonResponse("""
                {"records":[{"cycle_id":93845,"sleep_id":"ecfc6a15-4661-442f-a9a4-f160dd7afae8","user_id":1,
                  "created_at":"2026-11-29T11:25:44.774Z","updated_at":"2026-11-29T14:25:44.774Z","score_state":"SCORED",
                  "score":{"user_calibrating":false,"recovery_score":44,"resting_heart_rate":64,"hrv_rmssd_milli":31.813562,
                           "spo2_percentage":95.6875,"skin_temp_celsius":33.7}}],
                 "next_token":"page2"}
                """),
            _ => JsonResponse("""
                {"records":[{"cycle_id":93846,"sleep_id":"ecfc6a15-4661-442f-a9a4-f160dd7afae9","user_id":1,
                  "created_at":"2026-11-30T11:25:44.774Z","updated_at":"2026-11-30T14:25:44.774Z","score_state":"PENDING_SCORE"}],
                 "next_token":null}
                """));
        var start = new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);
        var end = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

        var recoveries = await client.GetRecoveriesAsync("at", start, end);

        recoveries.Should().HaveCount(2);
        recoveries[0].CycleId.Should().Be(93845);
        recoveries[0].Score!.RecoveryScore.Should().Be(44);
        recoveries[0].Score!.HrvRmssdMilli.Should().Be(31.813562m);
        recoveries[1].ScoreState.Should().Be("PENDING_SCORE");
        recoveries[1].Score.Should().BeNull();

        handler.Requests.Should().HaveCount(2);
        handler.Requests[0].Url.Should().Be("https://api.prod.whoop.com/developer/v2/recovery?limit=25&start=2026-11-23T12%3A00%3A00.000Z&end=2026-11-30T12%3A00%3A00.000Z");
        handler.Requests[1].Url.Should().EndWith("&nextToken=page2");
        handler.Requests.Should().OnlyContain(r => r.Authorization == "Bearer at");
    }

    [Fact]
    public async Task Sleep_Workout_Cycle_PathsAndFields()
    {
        var (client, handler) = Client(Config(),
            _ => JsonResponse("""{"records":[{"id":"ecfc6a15-4661-442f-a9a4-f160dd7afae8","cycle_id":93845,"start":"2026-11-29T02:25:44.774Z","end":"2026-11-29T10:25:44.774Z","timezone_offset":"-05:00","nap":false,"score_state":"SCORED","score":{"stage_summary":{"total_in_bed_time_milli":30272735,"sleep_cycle_count":3},"sleep_performance_percentage":98}}]}"""),
            _ => JsonResponse("""{"records":[{"id":"ecfc6a15-4661-442f-a9a4-f160dd7afae9","start":"2026-11-29T15:00:00Z","end":"2026-11-29T16:00:00Z","sport_name":"running","score_state":"SCORED","score":{"strain":8.2463,"distance_meter":1772.77,"zone_durations":{"zone_two_milli":300000}}}],"next_token":""}"""),
            _ => JsonResponse("""{"records":[{"id":93845,"start":"2026-11-29T02:25:44.774Z","score_state":"SCORED","score":{"strain":5.29,"kilojoule":8288.297,"average_heart_rate":68,"max_heart_rate":141},"step_count":8123}]}"""));
        var start = DateTimeOffset.UtcNow.AddDays(-1);
        var end = DateTimeOffset.UtcNow;

        var sleep = (await client.GetSleepsAsync("at", start, end)).Single();
        var workout = (await client.GetWorkoutsAsync("at", start, end)).Single();
        var cycle = (await client.GetCyclesAsync("at", start, end)).Single();

        sleep.Score!.StageSummary!.TotalInBedTimeMilli.Should().Be(30272735);
        sleep.Score.SleepPerformancePercentage.Should().Be(98);
        sleep.TimezoneOffset.Should().Be("-05:00");
        workout.SportName.Should().Be("running");
        workout.Score!.ZoneDurations!.ZoneTwoMilli.Should().Be(300000);
        cycle.End.Should().BeNull("the current cycle has no end");
        cycle.StepCount.Should().Be(8123);
        handler.Requests.Select(r => new Uri(r.Url).AbsolutePath).Should().Equal(
            "/developer/v2/activity/sleep", "/developer/v2/activity/workout", "/developer/v2/cycle");
    }

    [Fact]
    public async Task Unauthorized_And_RateLimit_CarryTheStatus()
    {
        var (client, _) = Client(Config(),
            _ => new HttpResponseMessage(HttpStatusCode.Unauthorized),
            _ =>
            {
                var r = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                r.Headers.Add("X-RateLimit-Reset", "42");
                return r;
            });

        var unauthorized = await client.Invoking(c => c.GetProfileAsync("at")).Should().ThrowAsync<WhoopApiException>();
        unauthorized.Which.StatusCode.Should().Be(401);

        var limited = await client.Invoking(c => c.GetProfileAsync("at")).Should().ThrowAsync<WhoopApiException>();
        limited.Which.StatusCode.Should().Be(429);
        limited.Which.Message.Should().Contain("42 seconds");
    }

    [Fact]
    public async Task TokenStore_RoundTripsEncrypted_AndDeletes()
    {
        var store = new FileWhoopTokenStore(Config(), new ReversingProtector());
        var athlete = Guid.NewGuid();
        var tokens = new WhoopTokens("secret-access", "secret-refresh", DateTimeOffset.UtcNow.AddHours(1), "offline");

        (await store.GetAsync(athlete)).Should().BeNull();
        await store.SaveAsync(athlete, tokens);

        (await store.GetAsync(athlete)).Should().Be(tokens);
        var onDisk = await File.ReadAllTextAsync(Directory.GetFiles(_tokenDir).Single());
        onDisk.Should().NotContain("secret-access").And.NotContain("secret-refresh");

        await store.DeleteAsync(athlete);
        (await store.GetAsync(athlete)).Should().BeNull();
    }

    [Fact]
    public async Task TokenStore_UnreadableFile_IsTreatedAsNotConnected()
    {
        var store = new FileWhoopTokenStore(Config(), new ReversingProtector());
        var athlete = Guid.NewGuid();
        Directory.CreateDirectory(_tokenDir);
        await File.WriteAllTextAsync(Path.Combine(_tokenDir, $"{athlete:N}.tokens"), "not-json");

        (await store.GetAsync(athlete)).Should().BeNull();
    }

    [Fact]
    public void StateStore_IssuesEightCharSingleUseStates()
    {
        var store = new InMemoryWhoopAuthStateStore();
        var athlete = Guid.NewGuid();

        var state = store.Issue(athlete);

        state.Should().HaveLength(8).And.MatchRegex("^[A-Za-z0-9]{8}$");
        store.Consume(state).Should().Be(athlete);
        store.Consume(state).Should().BeNull("a state can be used once");
    }

    [Fact]
    public void StateStore_ExpiredState_IsRejected()
    {
        var clock = new MutableClock(DateTimeOffset.UtcNow);
        var store = new InMemoryWhoopAuthStateStore(clock);
        var state = store.Issue(Guid.NewGuid());

        clock.Now += InMemoryWhoopAuthStateStore.Lifetime + TimeSpan.FromSeconds(1);

        store.Consume(state).Should().BeNull();
    }

    // ---- fakes ----

    private sealed record RecordedRequest(HttpMethod Method, string Url, string? Authorization, string? ContentType, string? Body);

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage>[] responses) : HttpMessageHandler
    {
        private int _next;
        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), request.Content?.Headers.ContentType?.MediaType, body));
            return responses[_next++](request);
        }
    }

    /// <summary>Stand-in for Data Protection: reverses the text, so plaintext never appears on disk.</summary>
    private sealed class ReversingProtector : ISecretProtector
    {
        public string Protect(string plaintext) => new(plaintext.Reverse().ToArray());
        public string Unprotect(string protectedText) => new(protectedText.Reverse().ToArray());
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
