using System.Security.Cryptography;
using Asp.Versioning;
using Bryk.Application.Common;
using Bryk.Application.Connections.Concept2;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace Bryk.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/connections/concept2")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class Concept2Controller(Concept2Service service, IConcept2Client client, ICurrentUserService currentUser,
    IMemoryCache states, IConfiguration configuration) : ControllerBase
{
    private const string CookieName = "bryk.concept2.state";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private static CookieOptions Cookie() => new() { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax,
        Path = "/api/v1/connections/concept2", MaxAge = Lifetime, IsEssential = true };
    private sealed class Pending(Guid athlete)
    {
        public Guid Athlete { get; } = athlete;
        public int Used;
    }

    /// <summary>Directs the athlete to the configured Logbook for read-only consent.</summary>
    [HttpGet("authorize")]
    public IActionResult Authorize()
    {
        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var url = client.AuthorizeUrl(state);
        states.Set("concept2:" + state, new Pending(currentUser.GetCurrentAthleteId()), Lifetime);
        Response.Cookies.Append(CookieName, state, Cookie());
        return Redirect(url);
    }

    /// <summary>Completes the single-use authorization started by this browser.</summary>
    [HttpGet("callback")]
    public async Task<IActionResult> CallbackAsync(string? code, string? state, string? error, CancellationToken ct)
    {
        var landing = configuration["Concept2:PostConnectRedirectUri"] ?? "/connections";
        IActionResult Finish(string outcome) => Redirect($"{landing}?concept2={outcome}");
        if (state is not { Length: 64 } || state != Request.Cookies[CookieName] ||
            !states.TryGetValue<Pending>("concept2:" + state, out var pending) || pending is null ||
            pending.Athlete != currentUser.GetCurrentAthleteId() || Interlocked.Exchange(ref pending.Used, 1) != 0)
            return Finish("invalid_state");
        states.Remove("concept2:" + state);
        Response.Cookies.Delete(CookieName, Cookie());
        if (!string.IsNullOrEmpty(error) || string.IsNullOrWhiteSpace(code)) return Finish("denied");
        try { await service.ConnectAsync(code, ct); }
        catch (Concept2ApiException) { return Finish("exchange_failed"); }
        return Finish("connected");
    }

    /// <summary>Reports whether the app is configured and the current athlete has linked a Logbook.</summary>
    [HttpGet("status")]
    public async Task<IActionResult> StatusAsync(CancellationToken ct) => Ok(await service.StatusAsync(ct));

    /// <summary>Imports workouts for seven calendar dates, ending on the athlete's current local date.</summary>
    [HttpPost("sync")]
    public async Task<IActionResult> SyncAsync([FromQuery] DateOnly? today, CancellationToken ct)
        => Ok(await service.SyncAsync(today ?? DateOnly.FromDateTime(DateTime.UtcNow), ct));

    /// <summary>Reads erg sessions in a window ending on the supplied local date.</summary>
    [HttpGet("sessions")]
    public async Task<IActionResult> SessionsAsync([FromQuery] DateOnly? today, CancellationToken ct,
        [FromQuery, System.ComponentModel.DataAnnotations.Range(1, 366)] int days = 30) =>
        Ok(await service.SessionsAsync(today ?? DateOnly.FromDateTime(DateTime.UtcNow), ct, days));

    /// <summary>Reads recorded strokes or splits for one result in the linked athlete's Logbook.</summary>
    [HttpGet("sessions/{resultId:long:min(1)}/timeline")]
    public async Task<IActionResult> TimelineAsync(long resultId, CancellationToken ct) =>
        Ok(await service.TimelineAsync(resultId, ct));

    /// <summary>Lists saved machines and resolves the machine for this workout.</summary>
    [HttpGet("sessions/{resultId:long:min(1)}/machine")]
    public async Task<IActionResult> MachineAsync(long resultId, [FromQuery] string sport, [FromServices] IErgMachines machines, CancellationToken ct)
        => Ok(await machines.ReadAsync(resultId, sport, ct));

    /// <summary>Saves a machine name and location or selects an existing machine.</summary>
    [HttpPut("sessions/{resultId:long:min(1)}/machine")]
    public async Task<IActionResult> SaveMachineAsync(long resultId, MachineChoice choice, [FromServices] IErgMachines machines, CancellationToken ct)
        => Ok(await machines.SaveAsync(resultId, choice, ct));

    /// <summary>Downloads the original Concept2 workout export for the linked athlete.</summary>
    [HttpGet("sessions/{resultId:long:min(1)}/export/{format}")]
    public async Task<IActionResult> ExportAsync(long resultId, string format, CancellationToken ct)
    {
        if (format is not ("csv" or "fit" or "tcx")) return BadRequest();
        try
        {
            var bytes = await service.ExportAsync(resultId, format, ct);
            return File(bytes, "application/octet-stream", $"concept2-{resultId}.{format}");
        }
        catch (Concept2ApiException ex) when (ex.Status == 404) { return NotFound(); }
    }

    /// <summary>Removes the athlete's local Logbook authorization.</summary>
    [HttpDelete]
    public async Task<IActionResult> DisconnectAsync(CancellationToken ct)
    {
        await service.DisconnectAsync(ct);
        return NoContent();
    }
}
