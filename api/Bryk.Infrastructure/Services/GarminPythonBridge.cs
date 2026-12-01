using System.Diagnostics;
using System.Text.Json;
using Bryk.Application.Connections;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Bryk.Infrastructure.Services;

/// <summary>
/// Demo-grade Garmin bridge: runs <c>scripts/garmin/bryk_garmin.py</c> (community <c>garminconnect</c>
/// library) and parses its single-JSON stdout. Replaced by the official Garmin Activity API client once
/// Bryk is accepted into the Garmin Connect Developer Program. Paths come from <c>Garmin:PythonPath</c> /
/// <c>Garmin:ScriptPath</c>, defaulting to the repo's <c>scripts/garmin</c> venv.
/// </summary>
public class GarminPythonBridge(IConfiguration config, IHostEnvironment env) : IGarminBridge
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private string ScriptDir => Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", "..", "scripts", "garmin"));
    private string PythonPath => config["Garmin:PythonPath"] ?? Path.Combine(ScriptDir, ".venv", "Scripts", "python.exe");
    private string ScriptPath => config["Garmin:ScriptPath"] ?? Path.Combine(ScriptDir, "bryk_garmin.py");

    public async Task<GarminStatus> GetStatusAsync(CancellationToken ct = default)
    {
        if (!File.Exists(PythonPath) || !File.Exists(ScriptPath))
        {
            return new GarminStatus(false, null, "Garmin bridge not installed");
        }

        var (exit, stdout, stderr) = await RunAsync(["status"], TimeSpan.FromSeconds(30), ct);
        if (exit != 0 || string.IsNullOrWhiteSpace(stdout))
        {
            return new GarminStatus(false, null, Trim(stderr));
        }

        var doc = JsonSerializer.Deserialize<StatusDto>(stdout, Json);
        return new GarminStatus(doc?.Connected ?? false, doc?.DisplayName, doc?.Error);
    }

    public async Task DisconnectAsync(CancellationToken ct = default)
    {
        if (!File.Exists(PythonPath) || !File.Exists(ScriptPath))
            throw new InvalidOperationException("Garmin bridge not installed.");

        var (exit, stdout, _) = await RunAsync(["logout"], TimeSpan.FromSeconds(30), ct);
        if (exit != 0 || JsonSerializer.Deserialize<StatusDto>(stdout, Json) is not { Connected: false })
            throw new InvalidOperationException("Garmin disconnect failed.");
    }

    public async Task<GarminFetchResult> FetchAsync(int days, string outputDirectory, CancellationToken ct = default)
    {
        var (exit, stdout, stderr) = await RunAsync(
            ["fetch", "--days", days.ToString(), "--out", outputDirectory], TimeSpan.FromMinutes(3), ct);

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (string.IsNullOrWhiteSpace(stdout))
        {
            throw new InvalidOperationException($"Garmin sync failed: {Trim(stderr) ?? $"exit code {exit}"}");
        }

        var doc = JsonSerializer.Deserialize<FetchDto>(stdout, Json) ?? new FetchDto();
        var activities = (doc.Activities ?? [])
            .Select(a => new GarminFetchedActivity(a.ActivityId ?? "", a.Name, a.Type, a.StartTimeLocal, a.File, a.Error))
            .ToList();

        return new GarminFetchResult(
            doc.From is { } f ? DateOnly.Parse(f) : today.AddDays(-days),
            doc.To is { } t ? DateOnly.Parse(t) : today,
            activities,
            doc.Error);
    }

    private async Task<(int Exit, string Stdout, string Stderr)> RunAsync(string[] args, TimeSpan timeout, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(PythonPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = ScriptDir,
        };
        psi.ArgumentList.Add("-I");
        psi.ArgumentList.Add(ScriptPath);
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["PYTHONIOENCODING"] = "utf-8";

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start the Garmin bridge.");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        var stdoutTask = process.StandardOutput.ReadToEndAsync(cts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(cts.Token);
        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw new InvalidOperationException("Garmin did not respond in time.");
        }

        return (process.ExitCode, await stdoutTask, await stderrTask);
    }

    private static string? Trim(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var lines = s.Trim().Split('\n');
        return lines[^1].Trim();
    }

    private sealed class StatusDto
    {
        public bool Connected { get; set; }
        public string? DisplayName { get; set; }
        public string? Error { get; set; }
    }

    private sealed class FetchDto
    {
        public string? From { get; set; }
        public string? To { get; set; }
        public string? Error { get; set; }
        public List<ActivityDto>? Activities { get; set; }
    }

    private sealed class ActivityDto
    {
        public string? ActivityId { get; set; }
        public string? Name { get; set; }
        public string? Type { get; set; }
        public string? StartTimeLocal { get; set; }
        public string? File { get; set; }
        public string? Error { get; set; }
    }
}
