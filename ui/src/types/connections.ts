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
