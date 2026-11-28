// Mirrors the 10-1 backend contract (Bryk.Application.Zones). Enums serialize as strings.

export type ZoneSport = 'Bike' | 'Run' | 'Swim'
export type ZoneMetric = 'Power' | 'Hr' | 'Pace'

export interface ZoneDto {
  zoneNumber: number
  lowerBound: number
  upperBound: number | null
  isOverride: boolean
}

export interface SportZonesResponse {
  sport: ZoneSport
  metric: ZoneMetric
  zones: ZoneDto[]
}

export interface ZonesResponse {
  sports: SportZonesResponse[]
}

export interface ZoneBoundDto {
  zoneNumber: number
  lowerBound: number
  upperBound: number | null
}

export interface ZoneOverrideRequest {
  zones: ZoneBoundDto[]
}

// ---- Zones page (thresholds + every zone set). Boundaries are fractions of the set's threshold, and
// pace fractions are speed (threshold pace / pace), so every set reads low → high effort.
export type UnitSystem = 'Metric' | 'Imperial'

export interface ZoneSetDto {
  metric: ZoneMetric
  threshold: number | null
  thresholdUpdatedOn: string | null
  thresholdSource: string | null
  thresholdMin: number
  thresholdMax: number
  optional: boolean
  zoneCount: number
  boundaries: number[]
  defaultBoundaries: number[]
  axisMin: number
  axisMax: number
  isCustomized: boolean
}

export interface SportZoneSettingsDto {
  sport: ZoneSport
  isCustomized: boolean
  sets: ZoneSetDto[]
}

export interface ZoneSettingsResponse {
  unitSystem: UnitSystem
  sports: SportZoneSettingsDto[]
}

export interface ZoneSetUpdateDto {
  metric: ZoneMetric
  threshold: number | null
  thresholdSource?: string | null
  boundaries: number[] | null
}

export interface SportZoneSettingsRequest {
  sets: ZoneSetUpdateDto[]
}

export interface HrTimeInZoneResponse {
  sport: ZoneSport
  days: number
  workouts: number
  totalSeconds: number
  zones: { zone: number; seconds: number }[]
}
