using Asp.Versioning;
using Bryk.Application.Training.Workouts.Streams;
using Bryk.Application.Zones;
using Bryk.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace Bryk.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class ZonesController(IZoneService zoneService, IWorkoutStreamService streamService) : ControllerBase
{
    /// <summary>Returns the current athlete's effective training zones for every sport that has a threshold.</summary>
    [HttpGet]
    public async Task<IActionResult> GetZonesAsync(CancellationToken cancellationToken)
    {
        ZonesResponse result = await zoneService.GetZonesAsync(cancellationToken);
        return Ok(result);
    }

    /// <summary>Thresholds, all zone sets per sport (fractions of threshold) and the unit system.</summary>
    [HttpGet("settings")]
    public async Task<IActionResult> GetSettingsAsync(CancellationToken cancellationToken)
        => Ok(await zoneService.GetSettingsAsync(cancellationToken));

    /// <summary>Seconds per heart-rate zone for one sport over the last N days (default 90).</summary>
    [HttpGet("time-in-zone")]
    public async Task<IActionResult> GetHrTimeInZoneAsync([FromQuery] Sport sport, [FromQuery] int days = 90, CancellationToken cancellationToken = default)
        => Ok(await streamService.GetHrTimeInZoneAsync(sport, days, cancellationToken));

    /// <summary>Saves thresholds and zone boundaries for one sport.</summary>
    [HttpPut("{sport}/settings")]
    public async Task<IActionResult> SaveSportSettingsAsync(Sport sport, [FromBody] SportZoneSettingsRequest request, CancellationToken cancellationToken)
        => Ok(await zoneService.SaveSportSettingsAsync(sport, request, cancellationToken));

    /// <summary>Sets the athlete's display units.</summary>
    [HttpPut("units")]
    public async Task<IActionResult> SetUnitsAsync([FromBody] UnitSystemRequest request, CancellationToken cancellationToken)
    {
        await zoneService.SetUnitSystemAsync(request.UnitSystem, cancellationToken);
        return NoContent();
    }

    /// <summary>Replaces the current athlete's zone overrides for one sport and returns that sport's effective zones.</summary>
    [HttpPut("{sport}")]
    public async Task<IActionResult> SetOverridesAsync(Sport sport, [FromBody] ZoneOverrideRequest request, CancellationToken cancellationToken)
    {
        SportZonesResponse result = await zoneService.SetOverridesAsync(sport, request, cancellationToken);
        return Ok(result);
    }

    /// <summary>Clears the current athlete's zone overrides for one sport, reverting it to computed zones.</summary>
    [HttpDelete("{sport}")]
    public async Task<IActionResult> ResetOverridesAsync(Sport sport, CancellationToken cancellationToken)
    {
        await zoneService.ResetOverridesAsync(sport, cancellationToken);
        return NoContent();
    }
}
