import { addDays } from '@/lib/coachPreview'
import type { ErgSession, ErgSport, WhoopDay } from '@/services/erg2'

export const machines: Record<ErgSport, string> = { Rowing: 'RowErg', SkiErg: 'SkiErg', Bike: 'BikeErg' }
export const ergMetrics = {
  seconds: { label: 'Work time', unit: 'min', divisor: 60 },
  meters: { label: 'Distance', unit: 'km', divisor: 1000 },
}
export const whoopMetrics = {
  dayStrain: { label: 'Day strain', unit: '/ 21', ceiling: 21 },
  recoveryScore: { label: 'Recovery', unit: '%', ceiling: 100 },
  hrvMs: { label: 'Heart rate variability', unit: 'ms', ceiling: undefined },
}
export type ErgMetric = keyof typeof ergMetrics
export type WhoopMetric = keyof typeof whoopMetrics

export function compareDays(today: string, count: number, sessions: ErgSession[], readings: WhoopDay[],
  machine: ErgSport | '', ergKey: ErgMetric, whoopKey: WhoopMetric) {
  const sessionsByDate = new Map<string, ErgSession[]>()
  for (const session of sessions) {
    if (machine && session.sport !== machine) continue
    const day = sessionsByDate.get(session.date) ?? []
    day.push(session)
    sessionsByDate.set(session.date, day)
  }
  const whoopByDate = new Map(readings.map(r => [r.date, r]))
  return Array.from({ length: count }, (_, index) => {
    const date = addDays(today, index + 1 - count)
    const list = sessionsByDate.get(date) ?? []
    const values = list.map(s => s[ergKey])
    const erg = values.length && values.every(v => v !== null)
      ? values.reduce((sum, v) => sum + v, 0) / ergMetrics[ergKey].divisor : null
    return { date, sessions: list, erg, whoop: whoopByDate.get(date)?.[whoopKey] ?? null }
  })
}

export function correlation(days: { erg: number | null; whoop: number | null }[]) {
  const pairs = days.flatMap(d => d.erg !== null && d.whoop !== null ? [[d.erg, d.whoop]] : [])
  const n = pairs.length
  if (n < 5) return { n, r: null, reason: 'Requires at least 5 paired days.' }
  const xMean = pairs.reduce((sum, [x]) => sum + x, 0) / n
  const yMean = pairs.reduce((sum, [, y]) => sum + y, 0) / n
  let cross = 0, xx = 0, yy = 0
  for (const [x, y] of pairs) {
    cross += (x - xMean) * (y - yMean)
    xx += (x - xMean) ** 2
    yy += (y - yMean) ** 2
  }
  if (pairs.every(([x]) => x === pairs[0][0]) || pairs.every(([, y]) => y === pairs[0][1]))
    return { n, r: null, reason: 'Both measurements need to vary.' }
  return { n, r: Math.max(-1, Math.min(1, cross / Math.sqrt(xx * yy))), reason: '' }
}
