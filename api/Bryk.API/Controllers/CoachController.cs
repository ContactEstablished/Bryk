using Asp.Versioning;
using Bryk.Application.Coach;
using Microsoft.AspNetCore.Mvc;

namespace Bryk.API.Controllers;

/// <summary>
/// The AI Coach weekly review. GET returns the latest review (204 when none has been run); POST runs a new
/// one (calls the model, ~5–15 s); apply/undo change next week's planned workouts.
/// A model failure is a 502 with a readable <c>error</c>.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public class CoachController(ICoachService coach) : ControllerBase
{
    [HttpGet("review")]
    public async Task<IActionResult> GetLatestAsync(CancellationToken ct)
    {
        var review = await coach.GetLatestAsync(ct);
        return review is null ? NoContent() : Ok(review);
    }

    [HttpPost("review")]
    public async Task<IActionResult> RunAsync(CancellationToken ct) => Ok(await coach.RunReviewAsync(ct));

    [HttpPost("review/apply")]
    public async Task<IActionResult> ApplyAsync([FromBody] CoachApplyRequest request, CancellationToken ct) =>
        Ok(await coach.ApplyAsync(request, ct));

    [HttpPost("review/undo")]
    public async Task<IActionResult> UndoAsync(CancellationToken ct) => Ok(await coach.UndoAsync(ct));
}
