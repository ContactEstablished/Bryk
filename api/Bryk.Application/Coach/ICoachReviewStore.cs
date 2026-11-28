namespace Bryk.Application.Coach;

/// <summary>
/// Keeps the latest Coach review per athlete. Demo-grade persistence (a JSON file per athlete) so a
/// review survives an API restart without a migration.
/// </summary>
public interface ICoachReviewStore
{
    Task<StoredCoachReview?> GetLatestAsync(Guid athleteId, CancellationToken ct = default);
    Task SaveAsync(Guid athleteId, StoredCoachReview review, CancellationToken ct = default);
}
