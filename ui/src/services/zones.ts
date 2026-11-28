import { apiFetch } from '@/services/api'
import type {
  ZonesResponse,
  SportZonesResponse,
  ZoneOverrideRequest,
  ZoneSport,
  ZoneSettingsResponse,
  SportZoneSettingsRequest,
  SportZoneSettingsDto,
  UnitSystem,
  HrTimeInZoneResponse,
} from '@/types/zones'

export async function getZones(): Promise<ZonesResponse> {
  const result = await apiFetch<ZonesResponse>('/zones')
  if (result === null) {
    throw new Error('Unexpected empty response from /zones')
  }
  return result
}

export async function saveZones(
  sport: ZoneSport,
  request: ZoneOverrideRequest,
): Promise<SportZonesResponse> {
  const result = await apiFetch<SportZonesResponse>(`/zones/${sport}`, {
    method: 'PUT',
    body: JSON.stringify(request),
  })
  if (result === null) {
    throw new Error(`Unexpected empty response from PUT /zones/${sport}`)
  }
  return result
}

export async function resetZones(sport: ZoneSport): Promise<void> {
  await apiFetch<null>(`/zones/${sport}`, { method: 'DELETE' })
}

export async function getZoneSettings(): Promise<ZoneSettingsResponse> {
  const result = await apiFetch<ZoneSettingsResponse>('/zones/settings')
  if (result === null) throw new Error('Unexpected empty response from /zones/settings')
  return result
}

export async function saveZoneSettings(
  sport: ZoneSport,
  request: SportZoneSettingsRequest,
): Promise<SportZoneSettingsDto> {
  const result = await apiFetch<SportZoneSettingsDto>(`/zones/${sport}/settings`, {
    method: 'PUT',
    body: JSON.stringify(request),
  })
  if (result === null) throw new Error(`Unexpected empty response from PUT /zones/${sport}/settings`)
  return result
}

export async function setUnitSystem(unitSystem: UnitSystem): Promise<void> {
  await apiFetch<null>('/zones/units', { method: 'PUT', body: JSON.stringify({ unitSystem }) })
}

export async function getHrTimeInZone(sport: ZoneSport, days = 90): Promise<HrTimeInZoneResponse> {
  const result = await apiFetch<HrTimeInZoneResponse>(`/zones/time-in-zone?sport=${sport}&days=${days}`)
  if (result === null) throw new Error('Unexpected empty response from /zones/time-in-zone')
  return result
}
