import type { UnitSystem, ZoneMetric, ZoneSport } from '@/types/zones'

// Zones page formatting. Thresholds arrive in metric units (pace: seconds per 100 m / per km); imperial
// only changes what's shown: /100yd (× 0.9144) and /mi (× 1.609344).

export const ZONE_NAMES = ['Recovery', 'Endurance', 'Tempo', 'Threshold', 'VO₂max', 'Anaerobic', 'Neuromuscular']

export function mss(seconds: number): string {
  const s = Math.round(seconds)
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`
}

export function paceFactor(sport: ZoneSport, units: UnitSystem): number {
  if (units !== 'Imperial') return 1
  return sport === 'Swim' ? 0.9144 : 1.609344
}

export function metricUnit(metric: ZoneMetric, sport: ZoneSport, units: UnitSystem): string {
  if (metric === 'Hr') return 'bpm'
  if (metric === 'Power') return 'W'
  if (sport === 'Swim') return units === 'Imperial' ? '/100yd' : '/100m'
  return units === 'Imperial' ? '/mi' : '/km'
}

export function metricLabel(metric: ZoneMetric): string {
  return metric === 'Hr' ? 'Heart rate' : metric
}

export function thresholdLabel(metric: ZoneMetric, sport: ZoneSport): string {
  if (metric === 'Hr') return 'Threshold heart rate'
  if (metric === 'Power') return sport === 'Bike' ? 'Functional threshold power (FTP)' : 'Critical power'
  return sport === 'Swim' ? 'Critical swim speed (CSS)' : 'Threshold pace'
}

/** A threshold in display units (pace as m:ss in the chosen distance unit). */
export function formatThreshold(metric: ZoneMetric, sport: ZoneSport, value: number, units: UnitSystem): string {
  return metric === 'Pace' ? mss(value * paceFactor(sport, units)) : String(Math.round(value))
}

/** A boundary fraction in the metric's own units. Pace fractions are speed, so pace = threshold / fraction. */
export function boundaryValue(metric: ZoneMetric, sport: ZoneSport, threshold: number, fraction: number, units: UnitSystem): string {
  return metric === 'Pace'
    ? mss((threshold / fraction) * paceFactor(sport, units))
    : String(Math.round(threshold * fraction))
}

/** Parses a typed boundary value (m:ss for pace, a number otherwise) back to a fraction, or null if unusable. */
export function parseBoundary(metric: ZoneMetric, sport: ZoneSport, threshold: number, text: string, units: UnitSystem): number | null {
  const t = text.trim()
  if (metric === 'Pace') {
    const m = /^(\d{1,2}):([0-5]?\d)$/.exec(t) ?? /^(\d+(?:\.\d+)?)$/.exec(t)
    if (!m) return null
    const secs = m[2] !== undefined ? Number(m[1]) * 60 + Number(m[2]) : Number(m[1])
    if (!(secs > 0)) return null
    return threshold / (secs / paceFactor(sport, units))
  }
  const v = Number(t)
  return Number.isFinite(v) && v > 0 ? v / threshold : null
}

/** Parses a typed threshold (m:ss for pace in display units) back to metric storage units. */
export function parseThreshold(metric: ZoneMetric, sport: ZoneSport, text: string, units: UnitSystem): number | null {
  const t = text.trim()
  if (metric === 'Pace') {
    const m = /^(\d{1,2}):([0-5]?\d)$/.exec(t)
    if (!m) return null
    return Math.round((Number(m[1]) * 60 + Number(m[2])) / paceFactor(sport, units))
  }
  const v = Math.round(Number(t))
  return Number.isFinite(v) && v > 0 ? v : null
}

export function hm(seconds: number): string {
  const m = Math.round(seconds / 60)
  return `${Math.floor(m / 60)}h ${String(m % 60).padStart(2, '0')}m`
}
