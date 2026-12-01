import { apiFetch } from '@/services/api'
import type {
  ConnectionsResponse,
  ConnectionSyncResponse,
  WhoopStatus,
  WhoopSyncResponse,
} from '@/types/connections'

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

export async function disconnectGarmin(): Promise<void> {
  await apiFetch<void>('/connections/garmin', { method: 'DELETE' })
}

// ---- WHOOP (OAuth; the API holds the tokens) ----

const API_BASE: string = import.meta.env.VITE_API_BASE_URL ?? '/api/v1'

/** Full-page navigation: the API redirects to WHOOP's consent screen, then back to /connections?whoop=… */
export const whoopAuthorizeUrl = `${API_BASE}/connections/whoop/authorize`

export async function getWhoopStatus(): Promise<WhoopStatus> {
  const result = await apiFetch<WhoopStatus>('/connections/whoop/status')
  if (result === null) throw new Error('Unexpected empty response from GET /connections/whoop/status')
  return result
}

// 409 when WHOOP is not connected; 502 when WHOOP fails.
export async function syncWhoop(days = 7): Promise<WhoopSyncResponse> {
  const result = await apiFetch<WhoopSyncResponse>(`/connections/whoop/sync?days=${days}`, { method: 'POST' })
  if (result === null) throw new Error('Unexpected empty response from POST /connections/whoop/sync')
  return result
}

export async function disconnectWhoop(): Promise<void> {
  await apiFetch<void>('/connections/whoop', { method: 'DELETE' })
}
