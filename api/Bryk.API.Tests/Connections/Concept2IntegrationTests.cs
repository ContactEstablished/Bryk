using System.Net;
using System.Net.Http.Json;
using System.Text;
using Bryk.API.Tests.Fixtures;
using Bryk.Application.Connections;
using Bryk.Application.Connections.Concept2;
using Bryk.Infrastructure.Services.Concept2;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bryk.API.Tests.Connections;

public sealed class Concept2IntegrationTests
{
    private const string Root = "/api/v1/connections/concept2";

    [Fact]
    public async Task BrowserConsent_Refresh_PaginatedSync_Repeat_AndDisconnect()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bryk-c2-" + Guid.NewGuid().ToString("N"));
        var handler = new Logbook();
        await using var baseFactory = new BrykWebApplicationFactory();
        await using var app = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Concept2:Host"] = "log-dev.concept2.com", ["Concept2:ClientId"] = "fixture",
                ["Concept2:ClientSecret"] = "fixture", ["Concept2:RedirectUri"] = "https://localhost" + Root + "/callback",
                ["Concept2:TokenDirectory"] = folder, ["Concept2:MachineDirectory"] = folder
            }));
            builder.ConfigureServices(s => s.AddHttpClient<IConcept2Client, Concept2Client>()
                .ConfigurePrimaryHttpMessageHandler(() => handler));
        });
        try
        {
            using var browser = app.CreateClient(new WebApplicationFactoryClientOptions
                { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            (await browser.GetFromJsonAsync<Concept2Status>(Root + "/status")).Should().Be(new Concept2Status(true, false));
            var begin = await browser.GetAsync(Root + "/authorize");
            var consent = begin.Headers.Location!;
            consent.Host.Should().Be("log-dev.concept2.com");
            var query = QueryHelpers.ParseQuery(consent.Query);
            query["scope"].ToString().Should().Be("results:read");
            var callback = Root + "/callback?code=fixture&state=" + query["state"];
            using var otherBrowser = app.CreateClient(new WebApplicationFactoryClientOptions
                { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
            (await otherBrowser.GetAsync(callback)).Headers.Location!.ToString().Should().EndWith("invalid_state");
            (await browser.GetAsync(callback)).Headers.Location!.ToString().Should().EndWith("=connected");
            (await browser.GetAsync(callback)).Headers.Location!.ToString().Should().EndWith("invalid_state");
            (await browser.GetFromJsonAsync<Concept2Status>(Root + "/status"))!.Connected.Should().BeTrue();
            async Task<ConnectionSyncResponse> Sync()
            {
                var response = await browser.PostAsync(Root + "/sync?today=2026-12-01", null);
                response.EnsureSuccessStatusCode();
                return (await response.Content.ReadFromJsonAsync<ConnectionSyncResponse>())!;
            }
            handler.ExpectedFrom = "2026-11-02";
            var sessions = await browser.GetFromJsonAsync<Concept2Session[]>(Root + "/sessions?today=2026-12-01");
            sessions.Should().HaveCount(2);
            sessions.Should().Contain(s => s.Sport == "Rowing" && s.Seconds == 601 && s.Meters == 2000);
            var timeline = await browser.GetFromJsonAsync<Concept2Timeline>(Root + "/sessions/1/timeline");
            timeline!.Strokes.Should().ContainSingle().Which.P.Should().Be(1300);
            timeline.Strokes[0].Hr.Should().Be(152);
            timeline.Summary!.HeartRate!.Recovery.Should().Be(118);
            timeline.Summary.DragFactor.Should().Be(115);
            timeline.Targets!.Pace.Should().Be(1300);
            timeline.Splits.Should().ContainSingle().Which.HeartRate!.Ending.Should().Be(155);
            timeline.Splits[0].Targets!.Watts.Should().Be(180);
            timeline.Splits[0].RestTime.Should().Be(300);
            timeline.IsInterval.Should().BeTrue();
            var machinePath = Root + "/sessions/1/machine";
            var created = await browser.PutAsJsonAsync(machinePath, new MachineChoice("Rowing", null, "Home erg", "Garage"));
            created.EnsureSuccessStatusCode();
            var registry = (await created.Content.ReadFromJsonAsync<WorkoutMachine>())!;
            registry.MonitorDetected.Should().BeTrue();
            registry.Selected.Should().Be(registry.Machines.Single().Id);
            var sameMonitor = await browser.GetFromJsonAsync<WorkoutMachine>(Root + "/sessions/3/machine?sport=Rowing");
            sameMonitor!.Selected.Should().Be(registry.Selected);
            var unnamedPath = Root + "/sessions/2/machine";
            var unnamed = await browser.GetFromJsonAsync<WorkoutMachine>(unnamedPath + "?sport=Rowing");
            unnamed!.MonitorDetected.Should().BeFalse();
            unnamed.Selected.Should().BeNull();
            (await browser.PutAsJsonAsync(unnamedPath, new MachineChoice("Rowing", registry.Selected, null, null))).EnsureSuccessStatusCode();
            (await browser.GetFromJsonAsync<WorkoutMachine>(unnamedPath + "?sport=Rowing"))!.Selected.Should().Be(registry.Selected);
            using var export = await browser.GetAsync(Root + "/sessions/1/export/csv");
            export.EnsureSuccessStatusCode();
            (await export.Content.ReadAsStringAsync()).Should().StartWith("time,distance");
            (await browser.GetAsync(Root + "/sessions/1/export/html")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await browser.GetAsync(Root + "/sessions/2/export/fit")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            var splitOnly = await browser.GetFromJsonAsync<Concept2Timeline>(Root + "/sessions/2/timeline");
            splitOnly!.Splits.Should().ContainSingle().Which.StrokeRate.Should().Be(28);
            handler.ExpectedFrom = "2025-12-02";
            (await browser.GetFromJsonAsync<Concept2Session[]>(Root + "/sessions?today=2026-12-01&days=365")).Should().HaveCount(2);
            handler.ExpectedFrom = "2026-11-25";
            var first = await Sync();
            first.Imported.Should().Be(2);
            first.Failed.Should().Be(1);
            var second = await Sync();
            second.Imported.Should().Be(0);
            second.Skipped.Should().Be(2);
            handler.Refreshes.Should().Be(1);
            var workoutUrl = "/api/v1/workouts/" + first.Activities[0].WorkoutId;
            var saved = await browser.GetFromJsonAsync<System.Text.Json.JsonElement>(workoutUrl);
            saved.GetProperty("sport").GetString().Should().Be("Rowing");
            saved.GetProperty("actualDurationSeconds").GetInt32().Should().Be(601);
            saved.GetProperty("avgHr").GetInt32().Should().Be(130);
            (await browser.DeleteAsync(Root)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await browser.GetFromJsonAsync<Concept2Status>(Root + "/status"))!.Connected.Should().BeFalse();
            (await browser.GetAsync(workoutUrl)).IsSuccessStatusCode.Should().BeTrue();
            (await browser.PostAsync(Root + "/sync", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    private sealed class Logbook : HttpMessageHandler
    {
        public int Refreshes { get; private set; }
        public string ExpectedFrom { get; set; } = "2026-11-25";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!;
            url.Host.Should().Be("log-dev.concept2.com");
            if (url.AbsolutePath == "/oauth/access_token")
            {
                var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(ct));
                form["scope"].ToString().Should().Be("results:read");
                if (form["grant_type"] == "refresh_token") Refreshes++;
                var seconds = Refreshes == 0 ? 30 : 3600;
                return Json($$"""{"access_token":"access","refresh_token":"refresh","expires_in":{{seconds}}}""");
            }
            request.Headers.Authorization!.Parameter.Should().Be("access");
            if (url.AbsolutePath == "/api/users/me/results/1/export/csv")
                return new(HttpStatusCode.OK) { Content = new StringContent("time,distance\n1,2") };
            if (url.AbsolutePath is "/api/users/me/results/1/export/fit" or "/api/users/me/results/3/export/fit")
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Convert.FromHexString("0e100000170000002e464954236f40000017000300010202028403048c0000280028e20100d38a")) };
            if (url.AbsolutePath == "/api/users/me/results/2/export/fit") return new(HttpStatusCode.NotFound);
            if (url.AbsolutePath == "/api/users/me/results/1") return Json("""
                {"data":{"drag_factor":115,"heart_rate":{"average":146,"recovery":118},"workout":{"targets":{"pace":1300},
                "intervals":[{"distance":450,"time":1200,"rest_time":300,"heart_rate":{"ending":155},"targets":{"watts":180}}]}}}
                """);
            if (url.AbsolutePath == "/api/users/me/results/1/strokes")
                return Json("""{"data":[{"t":10,"d":12,"p":1300,"spm":28,"hr":152}]}""");
            if (url.AbsolutePath == "/api/users/me/results/2/strokes")
                return new(HttpStatusCode.NotFound);
            if (url.AbsolutePath == "/api/users/me/results/2")
                return Json("""{"data":{"workout":{"splits":[{"time":600,"distance":210,"stroke_rate":28}]}}}""");
            var q = QueryHelpers.ParseQuery(url.Query);
            q["from"].ToString().Should().Be(ExpectedFrom);
            if (q["page"] == "1") return Json("""
                {"data":[{"user_id":3,"id":1,"date":"2026-11-27 23:58:00","type":"rower","time":6005,"distance":2000,"heart_rate":{"average":"130"}}],
                 "meta":{"pagination":{"current_page":1,"total_pages":2}}}
                """);
            return Json("""
                {"data":[{"user_id":3,"id":2,"date":"2026-11-27","type":"skierg","time":1000},{"user_id":3,"id":3,"date":"2026-11-27","type":"water","time":100}],
                 "meta":{"pagination":{"current_page":2,"total_pages":2}}}
                """);
        }
        private static HttpResponseMessage Json(string text) =>
            new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
    }
}
