import { defineStore } from 'pinia'
import { ref } from 'vue'
import { ApiError } from '@/services/api'
import {
  getZones,
  saveZones as saveZonesApi,
  resetZones as resetZonesApi,
  getZoneSettings,
  saveZoneSettings as saveZoneSettingsApi,
  setUnitSystem as setUnitSystemApi,
} from '@/services/zones'
import type {
  ZonesResponse,
  ZoneOverrideRequest,
  ZoneSport,
  ZoneSettingsResponse,
  SportZoneSettingsRequest,
  UnitSystem,
} from '@/types/zones'

export const useZonesStore = defineStore('zones', () => {
  const zones = ref<ZonesResponse | null>(null)
  const loading = ref(false)
  const error = ref<ApiError | Error | null>(null)

  async function loadZones() {
    loading.value = true
    error.value = null
    try {
      zones.value = await getZones()
    } catch (e) {
      error.value = e as ApiError | Error
    } finally {
      loading.value = false
    }
  }

  // Per-sport override write / reset, then a full re-fetch so every card reflects server truth
  // (computed-vs-override flags included). Re-throw so the section can surface the error.
  async function saveZones(sport: ZoneSport, request: ZoneOverrideRequest) {
    await saveZonesApi(sport, request)
    await loadZones()
  }

  async function resetZones(sport: ZoneSport) {
    await resetZonesApi(sport)
    await loadZones()
  }

  // ---- Zones page: thresholds + every set. Saving re-fetches /zones too, so workout targets elsewhere
  // in the app pick up the new numbers.
  const settings = ref<ZoneSettingsResponse | null>(null)
  const settingsError = ref<ApiError | Error | null>(null)

  async function loadSettings() {
    settingsError.value = null
    try {
      settings.value = await getZoneSettings()
    } catch (e) {
      settingsError.value = e as ApiError | Error
    }
  }

  async function saveSettings(sport: ZoneSport, request: SportZoneSettingsRequest) {
    const saved = await saveZoneSettingsApi(sport, request)
    if (settings.value) {
      settings.value = {
        ...settings.value,
        sports: settings.value.sports.map((s) => (s.sport === sport ? saved : s)),
      }
    }
    void loadZones()
    return saved
  }

  async function resetSport(sport: ZoneSport) {
    await resetZonesApi(sport)
    await Promise.all([loadSettings(), loadZones()])
  }

  async function setUnitSystem(unitSystem: UnitSystem) {
    if (settings.value) settings.value = { ...settings.value, unitSystem }
    await setUnitSystemApi(unitSystem)
  }

  return {
    zones, loading, error, loadZones, saveZones, resetZones,
    settings, settingsError, loadSettings, saveSettings, resetSport, setUnitSystem,
  }
})
