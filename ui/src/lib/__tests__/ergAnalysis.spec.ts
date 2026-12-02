import { mount, flushPromises } from '@vue/test-utils'
import { afterEach, expect, it, vi } from 'vitest'
import { createPinia } from 'pinia'
import { rowingDistances, rowingTimes } from '@/lib/rowingDistances'
import { logbookMedals, rankRowingEfforts } from '@/lib/rowingMedals'
import { bestEfforts } from '@/lib/ergEfforts'
import { paceWatts, timelineIntervals } from '@/lib/ergTimeline'
import ErgWorkoutTimeline from '@/components/training/ErgWorkoutTimeline.vue'
import ErgLogbookDetail from '@/components/training/ErgLogbookDetail.vue'
import type { ErgSession, ErgTimeline } from '@/services/erg2'

const session: ErgSession = { id: 'a', resultId: 1, start: '2026-12-01 18:00:00', date: '2026-12-01', sport: 'Rowing', seconds: 310, meters: 1240, avgHr: 144 }
const data: ErgTimeline = {
  strokes: Array.from({ length: 32 }, (_, i) => ({ t: i * 100, d: i * 400, p: 1250, spm: 26, hr: 145 + i % 5 })),
  splits: [{ time: 3100, distance: 1240, strokeRate: 26, heartRate: { average: 144, recovery: 110 }, restTime: 200, targets: { watts: 180 } }],
  targets: { pace: 1250, strokeRate: 26 }, isInterval: true,
}
afterEach(() => vi.unstubAllGlobals())

it('pages minute power independently of the official workout splits', async () => {
  const splits = Array.from({ length: 21 }, (_, i) => ({
    ...data.splits[0], time: i === 20 ? 1500 : 3000,
  }))
  const strokes = Array.from({ length: 615 }, (_, i) => ({ ...data.strokes[0], t: (i + 1) * 100, watts: 150 }))
  const view = mount(ErgLogbookDetail, { props: { session, data: { strokes, splits, isInterval: false } } })
  const minutes = view.get('details')
  const size = minutes.get('select')
  const records = () => minutes.findAll('tbody tr')
  expect(records()).toHaveLength(10)
  await minutes.findAll('button')[1].trigger('click')
  expect(records()[0].text()).toContain('10:00.0–11:00.0')
  await size.setValue('50')
  expect(records()).toHaveLength(50)
  await size.setValue('100')
  expect(records()).toHaveLength(100)
  await minutes.findAll('button')[1].trigger('click')
  expect(minutes.text()).toContain('101–103 of 103')
  expect(records().at(-1)!.text()).toContain('1:42:00.0–1:42:30.0')
  await size.setValue('all')
  expect(records()).toHaveLength(103)
  expect(view.get('table').findAll('tbody tr')).toHaveLength(21)
  view.unmount()
})

it('computes fixed-duration efforts and machine-normalized power, without crossing clock resets or gaps', () => {
  const [points] = timelineIntervals(data, 'Rowing')
  expect(bestEfforts([points]).map(e => e?.meters)).toEqual([240, 1200])
  expect(paceWatts(125)).toBeCloseTo(179.2)
  expect(bestEfforts([points.slice(0, 5), points.slice(5, 10)])).toEqual([null, null])
  expect(bestEfforts([[points[0], points[30]]])).toEqual([null, null])
  const irregular = points.slice(0, 8).map((p, i) => ({ ...p, end: i * 9, distance: i === 7 ? 300 : i * 40 }))
  expect(bestEfforts([irregular])[0]?.start).toBe(3)
})

it('ranks interpolated rowing distances without bridging missing strokes or rest', () => {
  expect(rowingTimes(data)).toEqual([25, 125, 250, null, null, null, null, null, null])
  const fragmented = { ...data, splits: [], strokes: [data.strokes[0], data.strokes[31]] }
  expect(rowingTimes(fragmented).every(t => t === null)).toBe(true)
  const short = data.strokes.slice(0,3)
  expect(rowingTimes({...fragmented, strokes: [...short, ...short]}).every(t => t === null)).toBe(true)
  expect(rowingTimes({...fragmented, splits: [{...data.splits[0], time: 1100, distance: 500}]})).toEqual([null,110,null,null,null,null,null,null,null])
})

it.each([[21097, '21.1k'], [42195, '42.2k']] as const)('awards the exact %i m cutoff and displays the longest gold effort', (meters, tag) => {
  function timesFor(distance: number) {
    const strokes = Array.from({ length: Math.ceil(distance / 40) + 1 }, (_, i) => {
      const m = Math.min(i * 40, distance)
      return { ...data.strokes[0], t: Math.round(m * 2.5), d: m * 10 }
    })
    return rowingTimes({ ...data, splits: [], strokes })
  }
  const index = rowingDistances.indexOf(meters)
  expect(timesFor(meters - 1)[index]).toBeNull()
  const times = timesFor(meters)
  expect(times[index]).toBeCloseTo(meters / 4, 0)
  const rankings = rankRowingEfforts([session], new Map([[session.id, times]]))
  expect(logbookMedals(rankings).get(session.id)?.distanceTag).toBe(tag)
})

it('shows real HR, official intervals, power and same-machine effort comparisons together', async () => {
  vi.stubGlobal('fetch', vi.fn(async (path: string) => {
    if (path.includes('/machine?')) return Response.json({machines: [], selected: null, monitorDetected: false})
    if (path.includes('/profile/required')) return Response.json({gender: 'Female'})
    return Response.json(data)
  }))
  const second = { ...session, id: 'b', resultId: 2, strokeRate: 27 }
  const bike = { ...second, sport: 'Bike' as const, id: 'c', resultId: 3 }
  const wrapper = mount(ErgWorkoutTimeline, { global: { plugins: [createPinia()] }, props: { session, sessions: [session, second, bike] } })
  await flushPromises()
  expect(wrapper.find('[aria-label="Heart rate over work time"]').exists()).toBe(true)
  expect(wrapper.find('[aria-label="Power from pace over work time"]').exists()).toBe(true)
  expect(wrapper.text()).toContain('Official intervals')
  expect(wrapper.text()).toContain('Recovery 110')
  expect(wrapper.text()).toContain('180 W')
  const button = wrapper.findAll('button').find(b => b.text().includes('Compare 2 RowErg workouts'))
  await button!.trigger('click')
  await flushPromises()
  expect(wrapper.text()).toContain('Period best')
  expect(wrapper.text()).toContain('1200.0 m')
  expect(wrapper.find('.portrait').attributes('src')).toContain('row-woman')
  expect(wrapper.text()).toContain('Gold')
  expect(wrapper.findAll('[aria-label="Rowing distance medals"] li')).toHaveLength(2)
  wrapper.unmount()
})
