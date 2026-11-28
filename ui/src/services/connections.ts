import { apiFetch } from '@/services/api'
import type { ConnectionsResponse, ConnectionSyncResponse } from '@/types/connections'

export async function getConnections(): Promise<ConnectionsResponse> {
  return (await apiFetch<ConnectionsResponse>('/connections')) ?? { providers: [] }
}

// 409 when Garmin is not signed in (scripts/garmin/Connect-Garmin.ps1).
export async function syncGarmin(days = 7): Promise<ConnectionSyncResponse> {
  const result = await apiFetch<ConnectionSyncResponse>(`/connections/garmin/sync?days=${days}`, {
    method: 'POST',
  })
  if (result === null) throw new Error('Unexpected empty response from POST /connections/garmin/sync')
  return result
}
