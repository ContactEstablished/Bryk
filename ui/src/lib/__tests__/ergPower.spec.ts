import { expect, it } from 'vitest'
import { applyExportWatts, type ErgTimeline, type ErgSplit } from '@/services/erg2'
import { workoutPower } from '@/lib/ergPower'

const split = (time: number, wattminutesTotal: number | null): ErgSplit =>
  ({ time, wattminutesTotal, distance: null, heartRate: null, strokeRate: null })
const stroke = (t: number, watts?: number) => ({ t, d: t, p: 1250, spm: 28, hr: null, watts })
it('weights uneven strokes, splits strokes across minute boundaries and labels partial coverage', () => {
  const data: ErgTimeline = { strokes: [stroke(100, 100), stroke(200, 100), stroke(300, 160),
    stroke(400, 160), stroke(500, 160), stroke(590, 160), stroke(640, 160)], splits: [split(660, 0)] }
  const result = workoutPower(data)
  expect(result.minutes[0]).toMatchObject({ watts: 140, covered: 600, source: 'Stroke watts' })
  expect(result.minutes[1]).toMatchObject({ watts: 160, covered: 40 })
  expect(result.splits[0]?.value).toBeCloseTo(140 + 4 * 160 / 60)
})
it('preserves an official 60-second total and uses pace only for strokes without watts', () => {
  const data = { strokes: [stroke(100, 0), stroke(200)], splits: [split(600, 101)] }
  const result = workoutPower(data)
  expect(result.minutes[0]).toMatchObject({ watts: 101, covered: 600, source: 'Logbook total' })
  expect(result.splits[0]).toEqual({ value: 101, source: 'Logbook' })
  const fallback = workoutPower({ ...data, splits: [] })
  expect(fallback.minutes[0].watts).toBeCloseTo(179.2 / 2)
  expect(fallback.minutes[0].source).toBe('Stroke watts + pace')
})
it('skips gaps and matches exported watts by work interval, time and distance', () => {
  const data = { strokes: [stroke(100), stroke(400), stroke(100)], splits: [split(400, null), split(100, null)], isInterval: true }
  applyExportWatts(data, 'Number,"Time (seconds)","Distance (meters)",Watts\n1,10,10,80\n2,40,40,90\n3,10,10,120')
  const result = workoutPower(data)
  expect(result.minutes.map(m => [m.group, m.watts, m.covered])).toEqual([[0, 80, 100], [1, 120, 100]])
})
