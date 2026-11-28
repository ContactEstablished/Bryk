using Bryk.Application.Common;
using Bryk.Application.Common.Validation;
using Bryk.Domain.Entities;
using Bryk.Domain.Interfaces;
using FluentValidation;
using ValidationException = Bryk.Application.Exceptions.ValidationException;

namespace Bryk.Application.Zones;

public class ZoneService(
    ICurrentUserService currentUser,
    IValidator<ZoneOverrideRequest> validator,
    IAthleteRepository athleteRepo,
    IAthleteSportZoneRepository zoneRepo,
    IUnitOfWork unitOfWork,
    TimeProvider? clock = null) : IZoneService
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    // ---------------------------------------------------------------- GET /zones (primary metric, absolute)

    public async Task<ZonesResponse> GetZonesAsync(CancellationToken ct = default)
    {
        var athleteId = currentUser.GetCurrentAthleteId();
        var athlete = await athleteRepo.GetWithSportProfilesAsync(athleteId, ct);
        var overrides = await zoneRepo.GetByAthleteIdAsync(athleteId, ct);

        var sports = new List<SportZonesResponse>();
        if (athlete is null)
        {
            return new ZonesResponse { Sports = sports };
        }

        foreach (var sport in ZoneModel.ZoneSports.OrderBy(s => s == Sport.Bike ? 0 : s == Sport.Run ? 1 : 2))
        {
            var def = ZoneModel.For(sport)[0];
            var profile = athlete.SportProfiles.FirstOrDefault(p => p.Sport == sport);
            if (ZoneModel.Threshold(profile, def.Metric, sport) is not { } t || t <= 0)
            {
                continue; // no threshold → no zones for this sport (graceful)
            }

            var rows = overrides.Where(o => o.Sport == sport && o.Metric == def.Metric).ToList();
            var bounds = EffectiveBoundaries(def, rows);
            var zones = ZoneModel.Bands(bounds)
                .Select(b =>
                {
                    var (low, high) = ZoneModel.ToAbsolute(def.Metric, t, b.Low, b.High);
                    return new ZoneDto
                    {
                        ZoneNumber = b.Zone,
                        LowerBound = low,
                        UpperBound = high,
                        IsOverride = rows.Any(r => r.ZoneNumber == b.Zone),
                    };
                })
                .ToList();

            sports.Add(new SportZonesResponse { Sport = sport, Metric = def.Metric, Zones = zones });
        }

        return new ZonesResponse { Sports = sports };
    }

    // ---------------------------------------------------------------- GET /zones/settings

    public async Task<ZoneSettingsResponse> GetSettingsAsync(CancellationToken ct = default)
    {
        var athleteId = currentUser.GetCurrentAthleteId();
        var athlete = await athleteRepo.GetWithSportProfilesAsync(athleteId, ct);
        var overrides = await zoneRepo.GetByAthleteIdAsync(athleteId, ct);

        var sports = ZoneModel.ZoneSports.Select(sport =>
        {
            var profile = athlete?.SportProfiles.FirstOrDefault(p => p.Sport == sport);
            var sets = ZoneModel.For(sport).Select(def =>
            {
                var rows = overrides.Where(o => o.Sport == sport && o.Metric == def.Metric).ToList();
                var (updatedOn, source) = Provenance(profile, def.Metric, sport);
                return new ZoneSetDto
                {
                    Metric = def.Metric,
                    Threshold = ZoneModel.Threshold(profile, def.Metric, sport),
                    ThresholdUpdatedOn = updatedOn,
                    ThresholdSource = source,
                    ThresholdMin = def.ThresholdMin,
                    ThresholdMax = def.ThresholdMax,
                    Optional = def.Optional,
                    ZoneCount = def.ZoneCount,
                    Boundaries = EffectiveBoundaries(def, rows).Select(b => Math.Round(b, 4)).ToList(),
                    DefaultBoundaries = def.DefaultBoundaries.Select(b => Math.Round(b, 4)).ToList(),
                    AxisMin = def.AxisMin,
                    AxisMax = def.AxisMax,
                    IsCustomized = rows.Count > 0,
                };
            }).ToList();
            return new SportZoneSettingsDto { Sport = sport, Sets = sets, IsCustomized = sets.Any(s => s.IsCustomized) };
        }).ToList();

        return new ZoneSettingsResponse { UnitSystem = athlete?.UnitSystem ?? UnitSystem.Metric, Sports = sports };
    }

    // ---------------------------------------------------------------- PUT /zones/{sport}/settings

    public async Task<SportZoneSettingsDto> SaveSportSettingsAsync(Sport sport, SportZoneSettingsRequest request, CancellationToken ct = default)
    {
        EnsureZoneSport(sport);
        var errors = new List<string>();
        foreach (var set in request.Sets)
        {
            var def = ZoneModel.Find(sport, set.Metric);
            if (def is null)
            {
                errors.Add($"{sport} has no {set.Metric} zones.");
                continue;
            }

            if (set.Threshold is { } t && (t <= 0 || t > 2000))
            {
                errors.Add($"{set.Metric}: threshold must be between 0 and 2000.");
            }

            if (set.Boundaries is { } b)
            {
                if (b.Count != def.ZoneCount - 1)
                {
                    errors.Add($"{set.Metric}: expected {def.ZoneCount - 1} boundaries, got {b.Count}.");
                }
                else if (b.Any(x => x < 0.2m || x > 3m))
                {
                    errors.Add($"{set.Metric}: boundaries must be between 20% and 300% of threshold.");
                }
                else if (b.Zip(b.Skip(1)).Any(p => p.Second - p.First < 0.005m))
                {
                    errors.Add($"{set.Metric}: boundaries must increase, at least 0.5% apart.");
                }
            }
        }

        if (request.Sets.GroupBy(s => s.Metric).Any(g => g.Count() > 1))
        {
            errors.Add("Each metric may appear once.");
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var athleteId = currentUser.GetCurrentAthleteId();
        var athlete = await athleteRepo.GetWithSportProfilesAsync(athleteId, ct)
                      ?? throw new KeyNotFoundException("Athlete not found.");
        var profile = athlete.SportProfiles.FirstOrDefault(p => p.Sport == sport);
        if (profile is null)
        {
            profile = new AthleteSportProfile { Id = Guid.NewGuid(), AthleteId = athleteId, Sport = sport, IsActive = true };
            athleteRepo.AddSportProfile(profile);
        }

        var today = DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
        var existing = await zoneRepo.GetByAthleteIdAsync(athleteId, ct);

        foreach (var set in request.Sets)
        {
            var def = ZoneModel.Find(sport, set.Metric)!;
            var current = ZoneModel.Threshold(profile, set.Metric, sport);
            if (set.Threshold != current)
            {
                SetThreshold(profile, set.Metric, sport, set.Threshold, today, set.ThresholdSource ?? "Entered manually");
            }

            foreach (var stale in existing.Where(o => o.Sport == sport && o.Metric == set.Metric))
            {
                zoneRepo.Remove(stale);
            }

            var bounds = set.Boundaries;
            if (bounds is null || bounds.Zip(def.DefaultBoundaries).All(p => Math.Abs(p.First - p.Second) < 0.0005m))
            {
                continue; // computed defaults: no override rows
            }

            foreach (var band in ZoneModel.Bands(bounds))
            {
                await zoneRepo.AddAsync(new AthleteSportZone
                {
                    Id = Guid.NewGuid(),
                    AthleteId = athleteId,
                    Sport = sport,
                    Metric = set.Metric,
                    ZoneNumber = band.Zone,
                    LowerPct = band.Low,
                    UpperPct = band.High,
                }, ct);
            }
        }

        await unitOfWork.SaveChangesAsync(ct);
        var refreshed = await GetSettingsAsync(ct);
        return refreshed.Sports.First(s => s.Sport == sport);
    }

    public async Task SetUnitSystemAsync(UnitSystem unitSystem, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(unitSystem))
        {
            throw new ValidationException(new[] { "Unknown unit system." });
        }

        var athlete = await athleteRepo.GetWithSportProfilesAsync(currentUser.GetCurrentAthleteId(), ct)
                      ?? throw new KeyNotFoundException("Athlete not found.");
        athlete.UnitSystem = unitSystem;
        await unitOfWork.SaveChangesAsync(ct);
    }

    // ---------------------------------------------------------------- legacy PUT/DELETE /zones/{sport}

    public async Task<SportZonesResponse> SetOverridesAsync(Sport sport, ZoneOverrideRequest request, CancellationToken ct = default)
    {
        await validator.ValidateOrThrowAsync(request, ct);
        EnsureZoneSport(sport);

        var def = ZoneModel.For(sport)[0];
        if (request.Zones.Any(z => z.ZoneNumber < 1 || z.ZoneNumber > def.ZoneCount))
        {
            throw new ValidationException(new[] { $"Zone numbers for {sport} must be between 1 and {def.ZoneCount}." });
        }

        var athleteId = currentUser.GetCurrentAthleteId();
        var athlete = await athleteRepo.GetWithSportProfilesAsync(athleteId, ct);
        var profile = athlete?.SportProfiles.FirstOrDefault(p => p.Sport == sport);
        if (ZoneModel.Threshold(profile, def.Metric, sport) is not { } t || t <= 0)
        {
            throw new ValidationException(new[] { $"Set your {sport} threshold before customizing its zones." });
        }

        var existing = await zoneRepo.GetByAthleteIdAsync(athleteId, ct);
        foreach (var stale in existing.Where(o => o.Sport == sport && o.Metric == def.Metric))
        {
            zoneRepo.Remove(stale);
        }

        foreach (var z in request.Zones)
        {
            var (lowPct, highPct) = ZoneModel.ToFraction(def.Metric, t, z.LowerBound, z.UpperBound);
            await zoneRepo.AddAsync(new AthleteSportZone
            {
                Id = Guid.NewGuid(),
                AthleteId = athleteId,
                Sport = sport,
                Metric = def.Metric,
                ZoneNumber = z.ZoneNumber,
                LowerPct = lowPct,
                UpperPct = highPct,
            }, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);
        var refreshed = await GetZonesAsync(ct);
        return refreshed.Sports.First(s => s.Sport == sport);
    }

    /// <summary>Clears every saved override (all metrics) for one sport.</summary>
    public async Task ResetOverridesAsync(Sport sport, CancellationToken ct = default)
    {
        EnsureZoneSport(sport);
        var athleteId = currentUser.GetCurrentAthleteId();
        var existing = await zoneRepo.GetByAthleteIdAsync(athleteId, ct);
        foreach (var stale in existing.Where(o => o.Sport == sport))
        {
            zoneRepo.Remove(stale);
        }

        await unitOfWork.SaveChangesAsync(ct);
    }

    // ---------------------------------------------------------------- helpers

    // Default boundaries with any saved per-zone rows laid over them. Rows written by the settings
    // endpoint cover every zone; legacy per-zone rows may cover just one, in which case its band edges
    // move the neighbouring boundaries with it.
    private static List<decimal> EffectiveBoundaries(ZoneModel.SetDefinition def, IReadOnlyList<AthleteSportZone> rows)
    {
        var bounds = def.DefaultBoundaries.ToList();
        foreach (var r in rows.OrderBy(r => r.ZoneNumber))
        {
            if (r.ZoneNumber >= 2 && r.ZoneNumber - 2 < bounds.Count)
            {
                bounds[r.ZoneNumber - 2] = r.LowerPct;
            }

            if (r.UpperPct is { } u && r.ZoneNumber - 1 < bounds.Count)
            {
                bounds[r.ZoneNumber - 1] = u;
            }
        }

        return bounds;
    }

    private static (DateOnly?, string?) Provenance(AthleteSportProfile? p, ZoneMetric metric, Sport sport) => p is null
        ? (null, null)
        : metric switch
        {
            ZoneMetric.Hr => (p.Lt2UpdatedOn, p.Lt2Source),
            ZoneMetric.Power when sport == Sport.Run => (p.CriticalPowerUpdatedOn, p.CriticalPowerSource),
            _ => (p.ThresholdUpdatedOn, p.ThresholdSource),
        };

    private static void SetThreshold(AthleteSportProfile p, ZoneMetric metric, Sport sport, decimal? value, DateOnly on, string source)
    {
        switch (metric)
        {
            case ZoneMetric.Hr:
                p.Lt2 = value; p.Lt2UpdatedOn = on; p.Lt2Source = source;
                break;
            case ZoneMetric.Power when sport == Sport.Run:
                p.CriticalPower = value; p.CriticalPowerUpdatedOn = on; p.CriticalPowerSource = source;
                break;
            default:
                p.ThresholdValue = value; p.ThresholdUpdatedOn = on; p.ThresholdSource = source;
                break;
        }
    }

    private static void EnsureZoneSport(Sport sport)
    {
        if (!ZoneModel.ZoneSports.Contains(sport))
        {
            throw new ValidationException(new[] { $"Zones are not defined for {sport}." });
        }
    }
}
