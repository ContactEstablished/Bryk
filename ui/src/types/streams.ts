// GET /workouts/{id}/streams — a completed workout's time series plus derived views.
export type StreamMetric = 'Power' | 'Hr' | 'Pace'

export interface WorkoutStreamSamples {
  intervalSeconds: number
  time: number[]
  distance: number[]
  heartRate: number[] | null
  power: number[] | null
  /** m/s */
  speed: number[] | null
  altitude: number[] | null
  cadence: number[] | null
  /** [lat, lng] per sample */
  position: [number, number][] | null
}

export interface WorkoutStreamSummary {
  maxHr: number | null
  avgPower: number | null
  normalizedPower: number | null
  maxPower: number | null
  avgSpeed: number | null
  maxSpeed: number | null
  avgCadence: number | null
  elevationGain: number | null
  calories: number | null
}

export interface WorkoutZoneTime {
  zone: number
  label: string
  low: number
  high: number | null
  seconds: number
}

export interface WorkoutZoneSet {
  metric: StreamMetric
  zones: WorkoutZoneTime[]
}

export interface WorkoutPeakCurve {
  metric: StreamMetric
  points: { seconds: number; value: number }[]
}

export interface WorkoutSplit {
  index: number
  distanceMeters: number
  seconds: number
  avgHr: number | null
  avgPower: number | null
  elevationChange: number
}

export interface WorkoutStreamsResponse {
  workoutId: string
  sport: string
  isSimulated: boolean
  route: { name: string; points: [number, number][] } | null
  samples: WorkoutStreamSamples
  summary: WorkoutStreamSummary
  zones: WorkoutZoneSet[]
  peaks: WorkoutPeakCurve[]
  splits: { unitMeters: number; items: WorkoutSplit[] } | null
}
