import { expect, it } from 'vitest'
import { compareDays, correlation } from '@/lib/erg2'
import type { ErgSession } from '@/services/erg2'
import { timelineIntervals } from '@/lib/ergTimeline'

it('keeps stroke timestamps and interval resets, converts monitor units and leaves unrecorded HR empty', () => {
  const stroke = { t: 43, p: 1340, d: 81, spm: 26, hr: 0 }
  const groups = timelineIntervals({ strokes: [stroke, { ...stroke, t: 7 }], splits: [] }, 'Rowing')
  expect(groups.map(group => group[0].end)).toEqual([4.3, 0.7])
  expect(groups[0][0]).toMatchObject({ distance: 8.1, pace: 134, rate: 26, hr: null })
})

it('places BikeErg split averages over their measured work durations and uses pace per kilometre', () => {
  const split = { time: 300, distance: 200, strokeRate: 80, heartRate: null }
  const [points] = timelineIntervals({ strokes: [], splits: [split, { ...split, time: 450 }] }, 'Bike')
  expect(points[0]).toMatchObject({ start: 0, end: 30, pace: 150, distance: 200 })
  expect(points[1]).toMatchObject({ start: 30, end: 75, pace: 225, distance: 400 })
})

it('pairs by local date, totals multiple sessions only once and keeps missing readings separate from zero', () => {
  const row: ErgSession = { id: 'a', resultId: 1, start: '2026-11-30', date: '2026-11-30', sport: 'Rowing', seconds: 600, meters: 2100, avgHr: null }
  const sessions: ErgSession[] = [row, { ...row, id: 'b', seconds: 300, sport: 'Bike', meters: null }]
  const readings = [{ date: row.date, dayStrain: 0, hrvMs: 50, recoveryScore: null }]
  const daily = compareDays('2026-12-01', 3, sessions, readings, '', 'seconds', 'dayStrain')
  expect(daily.map(d => [d.date, d.erg, d.whoop])).toEqual([
    ['2026-11-29', null, null], ['2026-11-30', 15, 0], ['2026-12-01', null, null],
  ])
  expect(compareDays(row.date, 1, sessions, readings, '', 'meters', 'hrvMs')[0].erg).toBeNull()
  expect(compareDays(row.date, 1, sessions, readings, 'Rowing', 'meters', 'hrvMs')[0]).toMatchObject({ erg: 2.1, whoop: 50 })
})
it('computes Pearson r only from enough varying, paired observations', () => {
  const days = Array.from({ length: 5 }, (_, i) => ({ erg: i * 2, whoop: 10 - i }))
  expect(correlation([...days, { erg: null, whoop: 13 }])).toMatchObject({ n: 5, r: -1 })
  expect(correlation(days.slice(1)).r).toBeNull()
  expect(correlation(days.map(d => ({ ...d, whoop: 0.1 }))).r).toBeNull()
})
