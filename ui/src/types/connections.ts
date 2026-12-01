export type ConnectionStatus = 'connected' | 'available' | 'coming_soon'

export interface ConnectionProvider {
  key: string
  name: string
  category: string
  description: string
  dataTypes: string[]
  status: ConnectionStatus
  accountName: string | null
  lastSyncedAtUtc: string | null
  importedActivities: number
  statusMessage: string | null
}

export interface ConnectionsResponse {
  providers: ConnectionProvider[]
}

export interface SyncedActivity {
  externalId: string
  name: string | null
  type: string | null
  startTimeLocal: string | null
  outcome: 'imported' | 'skipped' | 'failed'
  workoutId: string | null
  matchedPlannedWorkout: boolean
  message: string | null
}

export interface ConnectionSyncResponse {
  provider: string
  from: string
  to: string
  imported: number
  skipped: number
  failed: number
  activities: SyncedActivity[]
}

// ---- WHOOP (GET /connections/whoop/status, POST /connections/whoop/sync) ----

export interface WhoopStatus {
  configured: boolean
  connected: boolean
  accountName: string | null
  scope: string | null
  accessTokenExpiresAtUtc: string | null
  statusMessage: string | null
}

export interface WhoopImportedDay {
  date: string
  recoveryScore: number | null
  dayStrain: number | null
  restingHr: number | null
  hrvMs: number | null
  sleepHours: number | null
  sleepScore: number | null
  caloriesBurned: number | null
  avgHr: number | null
}

export interface WhoopSyncResponse {
  from: string
  to: string
  accountName: string | null
  daysUpdated: number
  workoutsImported: number
  workoutsSkipped: number
  days: WhoopImportedDay[]
  workouts: SyncedActivity[]
}
