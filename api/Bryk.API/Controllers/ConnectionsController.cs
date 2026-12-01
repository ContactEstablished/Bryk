using Asp.Versioning;
using Bryk.Application.Connections;
using Microsoft.AspNetCore.Mvc;

namespace Bryk.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class ConnectionsController(IConnectionsService connections) : ControllerBase
{
    [HttpDelete("garmin")]
    public async Task<IActionResult> DisconnectGarminAsync(CancellationToken cancellationToken)
    {
        await connections.DisconnectGarminAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Device / platform catalogue with live status for the providers Bryk can already sync (Garmin).</summary>
    [HttpGet]
    public async Task<IActionResult> GetAsync(CancellationToken cancellationToken)
    {
        ConnectionsResponse result = await connections.GetAsync(cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Imports the last <paramref name="days"/> (1–30, default 7) days of Garmin activities. 409 when Garmin
    /// is not connected.
    /// </summary>
    [HttpPost("garmin/sync")]
    public async Task<IActionResult> SyncGarminAsync([FromQuery] int days = 7, CancellationToken cancellationToken = default)
    {
        ConnectionSyncResponse result = await connections.SyncGarminAsync(days, cancellationToken);
        return Ok(result);
    }
}
