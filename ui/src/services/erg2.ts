import { apiFetch } from '@/services/api'

export type ErgSport = 'Rowing' | 'SkiErg' | 'Bike'
export interface ErgSession {
  id: string
  resultId: number
  start: string
  endedAt?: string
  strokeRate?: number | null
  date: string
  sport: ErgSport
  seconds: number | null
  meters: number | null
  avgHr: number | null
}
export interface WhoopDay {
  date: string
  dayStrain: number | null
  recoveryScore: number | null
  hrvMs: number | null
}
export async function readErgSessions(today: string, days = 30, signal?: AbortSignal) {
  return (await apiFetch<ErgSession[]>(`/connections/concept2/sessions?today=${today}&days=${days}`, { signal })) ?? []
}
export async function readWhoopDays(signal?: AbortSignal) {
  return (await apiFetch<WhoopDay[]>('/connections/whoop/days', { signal })) ?? []
}

export type ErgHeartRate = { average: number | null; min?: number | null; max?: number | null; ending?: number | null; rest?: number | null; recovery?: number | null }
export type ErgTargets = Partial<Record<'pace' | 'watts' | 'calories' | 'strokeRate' | 'heartRateZone', number | null>>
export interface ErgSplit {
  time: number | null; distance: number | null; strokeRate: number | null; heartRate: ErgHeartRate | null
  restTime?: number | null; restDistance?: number | null; caloriesTotal?: number | null; wattminutesTotal?: number | null
  targets?: ErgTargets | null
}
export interface ErgSummary extends ErgSplit {
  workoutType: string | null; timezone: string | null; source: string | null; date: string | null; type: string | null
  comments: string | null; verified: boolean | null; dragFactor: number | null; strokeCount: number | null
}
export interface ErgTimeline {
  strokes: { t: number | null; d: number | null; p: number | null; spm: number | null; hr: number | null; watts?: number | null }[]
  splits: ErgSplit[]
  summary?: ErgSummary | null
  targets?: ErgTargets | null
  isInterval?: boolean
}

export async function downloadErgExport(id: number, format: 'csv' | 'tcx' | 'fit') {
  const base = import.meta.env.VITE_API_BASE_URL ?? '/api/v1'
  const response = await fetch(`${base}/connections/concept2/sessions/${id}/export/${format}`)
  if (!response.ok) throw new Error(response.status === 404 ? 'Concept2 has no file in this format for this workout.' : 'The export could not be downloaded. Try again.')
  const url = URL.createObjectURL(await response.blob())
  const link = document.createElement('a')
  link.href = url
  link.download = `concept2-${id}.${format}`
  link.click()
  window.setTimeout(() => URL.revokeObjectURL(url), 1000)
}

// The Concept2 export is a numeric table with quoted column names. Match the
// monitor's time and distance within each interval, never assume equal row order.
export function applyExportWatts(data: ErgTimeline, csv: string) {
  const lines = csv.trim().split(/\r?\n/)
  const fields = (line: string) => (line.match(/("(?:[^"]|"")*"|[^,]*)(?:,|$)/g) ?? [])
    .map(field => field.replace(/,$/, '').trim().replace(/^"|"$/g, '').replaceAll('""', '"'))
  const header = fields((lines.shift() ?? '').replace(/^\uFEFF/, ''))
  const [ti, di, wi] = ['Time (seconds)', 'Distance (meters)', 'Watts'].map(h => header.indexOf(h))
  if (ti < 0 || di < 0 || wi < 0) return
  const readings = new Map<string, number>()
  let interval = 0, last = -1
  for (const line of lines) {
    const row = fields(line)
    if (!row[ti] || !Number.isFinite(Number(row[ti]))) continue
    const time = Math.round(Number(row[ti]) * 10)
    if (time < last) interval++
    last = time
    const watts = Number(row[wi])
    if (row[di] && row[wi] && Number.isFinite(watts) && watts >= 0)
      readings.set([interval, time, Math.round(Number(row[di]) * 10)].join('/'), watts)
  }
  interval = 0
  last = -1
  for (const stroke of data.strokes) {
    if (stroke.t == null) continue
    if (stroke.t < last) interval++
    last = stroke.t
    stroke.watts ??= readings.get([interval, stroke.t, stroke.d].join('/'))
  }
}

export async function readErgTimeline(resultId: number, signal: AbortSignal, includeExportWatts = false) {
  const path = `/connections/concept2/sessions/${resultId}`
  const data = await apiFetch<ErgTimeline>(path + '/timeline', { signal })
  if (includeExportWatts && data?.strokes.some(s => s.watts == null)) {
    try {
      const base = import.meta.env.VITE_API_BASE_URL ?? '/api/v1'
      const response = await fetch(base + path + '/export/csv', { signal })
      if (response.ok) applyExportWatts(data, await response.text())
    } catch (error) {
      if (signal.aborted) throw error
      // The stroke pace remains available when Concept2 cannot serve its optional export.
    }
  }
  return data
}
