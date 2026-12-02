import { addDays } from '@/lib/coachPreview'
import { localTodayIso } from '@/lib/todaySession'

export interface SleepStages {
  totalInBedTimeMilli: number | null
  totalAwakeTimeMilli: number | null
  totalNoDataTimeMilli: number | null
  totalLightSleepTimeMilli: number | null
  totalSlowWaveSleepTimeMilli: number | null
  totalRemSleepTimeMilli: number | null
  sleepCycleCount: number | null
  disturbanceCount: number | null
}

export interface WhoopSleep {
  id: string
  start: string
  end: string
  timezoneOffset: string | null
  nap: boolean
  scoreState: string | null
  score: { sleepPerformancePercentage: number | null; stageSummary: SleepStages | null } | null
}

export const stageTypes = [
  { key: 'totalLightSleepTimeMilli', label: 'Light sleep', color: '#a9a7ef' },
  { key: 'totalSlowWaveSleepTimeMilli', label: 'Deep (slow-wave)', color: '#7569bc' },
  { key: 'totalRemSleepTimeMilli', label: 'REM sleep', color: '#5fa8ad' },
  { key: 'totalAwakeTimeMilli', label: 'Awake', color: '#d6a65a' },
  { key: 'totalNoDataTimeMilli', label: 'No data', color: '#8b919b' },
] as const

export function timeAsleep(s: SleepStages | null | undefined) {
  if (s?.totalLightSleepTimeMilli == null || s.totalSlowWaveSleepTimeMilli == null || s.totalRemSleepTimeMilli == null) return null
  return s.totalLightSleepTimeMilli + s.totalSlowWaveSleepTimeMilli + s.totalRemSleepTimeMilli
}

export function duration(ms: number | null | undefined) {
  if (ms == null) return '—'
  if (ms > 0 && ms < 60000) return '<1m'
  const minutes = Math.round(ms / 60000)
  return minutes >= 60 ? `${Math.floor(minutes / 60)}h ${minutes % 60}m` : `${minutes}m`
}

function shiftedStamp(iso: string, offset: string | null) {
  const match = /^([+-])(\d{2}):?(\d{2})$/.exec(offset ?? '')
  const minutes = match ? (match[1] === '-' ? -1 : 1) * (Number(match[2]) * 60 + Number(match[3])) : 0
  const shifted = new Date(Date.parse(iso) + minutes * 60000)
  return { shifted, utc: Boolean(match) }
}

export function sessionStamp(iso: string, offset: string | null, options: Intl.DateTimeFormatOptions) {
  const { shifted, utc } = shiftedStamp(iso, offset)
  return shifted.toLocaleString(undefined, { ...options, timeZone: utc ? 'UTC' : undefined })
}

export function wakeDate(s: WhoopSleep) {
  const { shifted, utc } = shiftedStamp(s.end, s.timezoneOffset)
  return utc ? shifted.toISOString().slice(0, 10) : localTodayIso(shifted)
}

export function sleepWeek(records: WhoopSleep[], end: string) {
  const nights = new Map<string, WhoopSleep>()
  for (const s of records) {
    if (s.nap || s.scoreState !== 'SCORED' || !s.score?.stageSummary) continue
    const date = wakeDate(s)
    const prev = nights.get(date)
    if (!prev || Date.parse(s.end) - Date.parse(s.start) > Date.parse(prev.end) - Date.parse(prev.start)) nights.set(date, s)
  }
  return Array.from({ length: 7 }, (_, i) => {
    const date = addDays(end, i - 6)
    return { date, stages: nights.get(date)?.score?.stageSummary }
  })
}
