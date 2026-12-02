import { flushPromises, mount } from '@vue/test-utils'
import { expect, it, vi } from 'vitest'
import { localTodayIso } from '@/lib/todaySession'
import { readErgSessions, readErgTimeline, readWhoopDays } from '@/services/erg2'
import Erg2View from '../Erg2View.vue'

vi.mock('@/services/erg2', async original => ({
  ...await original<typeof import('@/services/erg2')>(),
  readErgSessions: vi.fn(), readWhoopDays: vi.fn(), readErgTimeline: vi.fn(),
}))

it('pages the logbook without limiting the workouts available for comparison', async () => {
  const date = localTodayIso()
  vi.mocked(readErgSessions).mockResolvedValue(Array.from({ length: 103 }, (_, id) => ({
    id: String(id), resultId: id, date, start: date + 'T12:00:00', sport: 'Rowing',
    meters: 1000 + id, seconds: 300, avgHr: null,
  })))
  vi.mocked(readWhoopDays).mockResolvedValue([])
  const view = mount(Erg2View, { global: { stubs: {
    AppShell: { template: '<main><slot /></main>' }, WorkoutTabs: true,
    ErgDailyChart: true, ErgWorkoutTimeline: true,
  } } })
  await flushPromises()
  await view.setProps({ requestedId: '101', requestedDate: date })
  expect(view.getComponent({ name: 'ErgWorkoutTimeline' }).props('session').id).toBe('101')
  const log = view.get('[aria-labelledby="logbook-heading"]')
  const size = log.get('select')
  const buttons = () => log.findAll('button')
  const entries = () => log.findAll('tbody tr')
  expect(entries()).toHaveLength(10)
  expect(buttons()[0].element.disabled).toBe(true)
  await buttons()[1].trigger('click')
  expect(log.text()).toContain('11–20 of 103')
  expect(entries()[0].text()).toContain('1,010 m')
  await buttons()[0].trigger('click')
  expect(log.text()).toContain('1–10 of 103')
  await size.setValue('50')
  expect(entries()).toHaveLength(50)
  await size.setValue('100')
  expect(entries()).toHaveLength(100)
  await buttons()[1].trigger('click')
  expect(entries()).toHaveLength(3)
  expect(buttons()[1].element.disabled).toBe(true)
  expect(view.getComponent({ name: 'ErgWorkoutTimeline' }).props('sessions')).toHaveLength(103)
  await size.setValue('all')
  expect(entries()).toHaveLength(103)
  expect(buttons()).toHaveLength(0)
  view.unmount()
})

it('marks all ranked distances across pages in the all-machine Concept2 logbook', async () => {
  const date = localTodayIso()
  vi.mocked(readErgSessions).mockResolvedValue(Array.from({ length: 12 }, (_, id) => ({
    id: String(id), resultId: id, date, start: date + 'T12:00:00', sport: id ? 'Rowing' : 'Bike',
    meters: 2000, seconds: 530, avgHr: null,
  })))
  vi.mocked(readWhoopDays).mockResolvedValue([])
  vi.mocked(readErgTimeline).mockImplementation(async id => ({
    isInterval: true, strokes: [], splits: [
      { distance: 500, time: 1400 - id, strokeRate: null, heartRate: null },
      { distance: 2000, time: 5000 + Math.abs(9 - id), strokeRate: null, heartRate: null },
    ],
  }))
  const view = mount(Erg2View, { props: { allErgs: true }, global: { stubs: {
    AppShell: { template: '<main><slot /></main>' }, WorkoutTabs: true, ErgDailyChart: true,
    ErgOverview: true, ErgMachinePicker: true, ErgBestEfforts: true, ErgLogbookDetail: true,
  } } })
  await flushPromises()
  const log = view.get('[aria-labelledby="logbook-heading"]')
  const entries = () => log.findAll('tbody tr')
  expect(entries()[0].find('summary').exists()).toBe(false)
  expect(entries()[1].find('summary').exists()).toBe(false)
  expect(entries()[9].get('summary').attributes('title')).toBe('Gold · 2 km, Bronze · 500 m')
  expect(entries()[9].get('summary img').attributes('src')).toContain('gold-medal')
  expect(entries()[9].get('summary').text()).toBe('2k')
  await log.findAll('button').at(-1)!.trigger('click')
  expect(entries()[0].get('summary img').attributes('src')).toContain('silver-medal')
  expect(entries()[1].get('summary').attributes('title')).toBe('Gold · 500 m')
  await view.setProps({ allErgs: false })
  await flushPromises()
  expect(view.get('h2').text()).toBe('Rowing')
  expect(log.text()).not.toContain('BikeErg')
  expect(view.getComponent({ name: 'ErgWorkoutTimeline' }).props('sessions')).toHaveLength(11)
  view.unmount()
})
