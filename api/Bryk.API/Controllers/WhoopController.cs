using Asp.Versioning;
using Bryk.Application.Connections.Whoop;
using Microsoft.AspNetCore.Mvc;

namespace Bryk.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/connections/whoop")]
public class WhoopController(IWhoopService whoop, IWhoopImportService importer, IConfiguration config) : ControllerBase
{
    /// <summary>Where the browser lands after WHOOP's consent screen, unless <c>Whoop:PostConnectRedirectUri</c> says otherwise.</summary>
    public const string DefaultPostConnectRedirect = "http://localhost:5173/connections";

    /// <summary>Starts the connect flow: redirects the browser to WHOOP's consent screen. 409 when WHOOP is not configured.</summary>
    [HttpGet("authorize")]
    public IActionResult Authorize() => Redirect(whoop.GetAuthorizeUrl());

    /// <summary>
    /// WHOOP's OAuth redirect target (register this URL in the WHOOP Developer Dashboard). Stores the tokens,
    /// then sends the browser back to the app with <c>?whoop=connected</c> or <c>?whoop=error&amp;reason=…</c>.
    /// </summary>
    [HttpGet("callback")]
    public async Task<IActionResult> CallbackAsync(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken cancellationToken)
    {
        WhoopCallbackResult result = await whoop.CompleteAuthorizationAsync(code, state, error, cancellationToken);
        var target = config["Whoop:PostConnectRedirectUri"] is { Length: > 0 } uri ? uri : DefaultPostConnectRedirect;
        var query = result.Connected ? "whoop=connected" : "whoop=error&reason=" + Uri.EscapeDataString(result.Error ?? "unknown");
        return Redirect($"{target}{(target.Contains('?') ? '&' : '?')}{query}");
    }

    /// <summary>Whether WHOOP is configured and connected for the current athlete, with the WHOOP account name.</summary>
    [HttpGet("status")]
    public async Task<IActionResult> GetStatusAsync(CancellationToken cancellationToken)
    {
        WhoopStatusResponse result = await whoop.GetStatusAsync(cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Read-only pull of the last <paramref name="days"/> (1–30, default 7) days: profile, body measurements,
    /// cycles, recoveries, sleeps and workouts. Nothing is saved. 409 when not connected, 502 when WHOOP fails.
    /// </summary>
    [HttpGet("data")]
    public async Task<IActionResult> GetDataAsync([FromQuery] int days = 7, CancellationToken cancellationToken = default)
    {
        WhoopDataResponse result = await whoop.GetDataAsync(days, cancellationToken);
        return Ok(result);
    }

    /// <summary>Scored WHOOP measurements by the athlete's local cycle or wake date.</summary>
    [HttpGet("days")]
    public async Task<IActionResult> GetDailyReadingsAsync(CancellationToken ct) =>
        Ok(await whoop.GetDailyReadingsAsync(ct));

    /// <summary>WHOOP sleep sessions from the last 30 days, including naps and unscored sessions.</summary>
    [HttpGet("sleeps")]
    public async Task<IActionResult> GetSleepsAsync(CancellationToken cancellationToken) =>
        Ok(await whoop.GetSleepsAsync(cancellationToken));

    /// <summary>
    /// Imports the last <paramref name="days"/> (1–30, default 7) days into Bryk: recovery, resting HR, HRV,
    /// sleep and calories into daily wellness, and scored workouts as completed workouts. Re-runnable.
    /// 409 when not connected, 502 when WHOOP fails.
    /// </summary>
    [HttpPost("sync")]
    public async Task<IActionResult> SyncAsync([FromQuery] int days = 7, CancellationToken cancellationToken = default)
    {
        WhoopSyncResponse result = await importer.SyncAsync(days, cancellationToken);
        return Ok(result);
    }

    /// <summary>Disconnects WHOOP: revokes access at WHOOP (best effort) and deletes the stored tokens.</summary>
    [HttpDelete]
    public async Task<IActionResult> DisconnectAsync(CancellationToken cancellationToken)
    {
        await whoop.DisconnectAsync(cancellationToken);
        return NoContent();
    }
}
