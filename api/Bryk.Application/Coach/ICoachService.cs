namespace Bryk.Application.Coach;

/// <summary>
/// The AI Coach weekly review for the current athlete: the model reads yesterday, this week and the last six
/// weeks and proposes changes to the coming week; the athlete accepts some and applies them to the plan.
/// </summary>
public interface ICoachService
{
    /// <summary>The latest review, or null when none has been run yet.</summary>
    Task<CoachReviewResponse?> GetLatestAsync(CancellationToken ct = default);

    /// <summary>Gathers the data, asks the model, validates its proposals and stores the new review.</summary>
    Task<CoachReviewResponse> RunReviewAsync(CancellationToken ct = default);

    /// <summary>Applies the accepted proposals to the plan; the review then locks.</summary>
    Task<CoachReviewResponse> ApplyAsync(CoachApplyRequest request, CancellationToken ct = default);

    /// <summary>Restores the sessions changed by the last Apply and reopens the review.</summary>
    Task<CoachReviewResponse> UndoAsync(CancellationToken ct = default);
}
