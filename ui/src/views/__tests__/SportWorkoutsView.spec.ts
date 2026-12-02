import { createTestingPinia } from '@pinia/testing'
import { flushPromises, mount, RouterLinkStub } from '@vue/test-utils'
import { beforeEach, expect, it, vi } from 'vitest'
import SportWorkoutsView from '../SportWorkoutsView.vue'
import { getWorkouts } from '@/services/training'
import { readWhoopDays } from '@/services/erg2'
import { getWorkoutStreams } from '@/services/streams'
import { useProfileStore } from '@/stores/profile'
import { nextTick } from 'vue'
import { localTodayIso } from '@/lib/todaySession'
import type { WorkoutResponse } from '@/types/training'
import type { WorkoutStreamsResponse } from '@/types/streams'

vi.mock('@/services/training', () => ({ getWorkouts: vi.fn() }))
vi.mock('@/services/streams', () => ({ getWorkoutStreams: vi.fn() }))
vi.mock('@/services/erg2', () => ({ readWhoopDays: vi.fn() }))
const date = localTodayIso()
const record: WorkoutResponse = {
  id: 'run1', sport: 'Run', completedDate: date, plannedWorkoutId: null, trainingPlanId: null,
  actualDurationSeconds: 1800, actualDistanceMeters: 5000, avgHr: 135, maxHr: 144, isLoadOverride: false,
  computedLoad: null, loadOverride: null, effectiveLoad: null, rpe: null, notes: null, stepResults: [],
}
const samples: WorkoutStreamsResponse['samples'] = {
  intervalSeconds: 1, time: [0, 1], distance: [0, 3], heartRate: [130, 131], power: null, speed: null,
  cadence: null, altitude: null, position: null,
}
function mountView() {
  return mount(SportWorkoutsView, {
    props: { sport: 'Run', title: 'Running', slug: 'running' },
    global: { plugins: [createTestingPinia({ createSpy: vi.fn })], stubs: {
      AppShell: { template: '<main><slot /></main>' }, WorkoutTabs: true, RouterLink: RouterLinkStub,
      ErgDailyChart: true, EffortProfileChart: true,
    } },
  })
}
beforeEach(() => {
  vi.resetAllMocks()
  vi.mocked(readWhoopDays).mockResolvedValue([])
})
it('loads every history page for the sport and excludes simulated streams from the overview', async () => {
  const records = Array.from({ length: 103 }, (_, i) => ({ ...record, id: 'run' + i }))
  vi.mocked(getWorkouts).mockImplementation(async ({ skip = 0 } = {}) => records.slice(skip, skip + 100))
  vi.mocked(getWorkoutStreams).mockResolvedValue({ isSimulated: true, samples } as WorkoutStreamsResponse)
  const view = mountView()
  await flushPromises()
  expect(getWorkouts).toHaveBeenNthCalledWith(2, expect.objectContaining({ skip: 100, sport: 'Run' }))
  expect(view.get('[aria-label="Workout history"]').findAll('tbody tr')).toHaveLength(10)
  expect(view.get('[aria-label="Workout overview"]').text()).toContain('6:00 /km')
  await view.setProps({ requestedId: 'run102', requestedDate: date })
  await flushPromises()
  expect(getWorkoutStreams).toHaveBeenLastCalledWith('run102')
  expect(view.find('[aria-label="Workout timeline"]').exists()).toBe(false)
  expect(view.getComponent({ name: 'ErgDailyChart' }).props('points').at(-1).value).toBe(3090)
  await view.setProps({ requestedId: 'unavailable', requestedDate: '2020-06-01' })
  await flushPromises()
  expect(getWorkouts).toHaveBeenLastCalledWith(expect.objectContaining({ to: '2020-06-01', skip: 100 }))
  expect(view.get('[aria-label="Workout overview"]').text()).toContain('selected workout is unavailable')
  view.unmount()
})
it('shows recorded HR and discards old workout details when switching to an empty sport', async () => {
  vi.mocked(getWorkouts).mockResolvedValueOnce([record]).mockResolvedValueOnce([record])
  vi.mocked(getWorkoutStreams).mockResolvedValue({ isSimulated: false, samples } as WorkoutStreamsResponse)
  const view = mountView()
  await flushPromises()
  expect(view.getComponent({ name: 'EffortProfileChart' }).props('samples')).toEqual(samples)
  await view.setProps({ sport: 'Yoga', title: 'Yoga', slug: 'yoga' })
  await flushPromises()
  expect(view.get('[aria-label="Workout overview"]').text()).toContain('No yoga workouts recorded')
  expect(view.find('[aria-label="Workout timeline"]').exists()).toBe(false)
  expect(view.find('[aria-label="Workout history"]').exists()).toBe(false)
  view.unmount()
})

it('uses the saved profile for the sport artwork even with an empty history', async () => {
  vi.mocked(getWorkouts).mockResolvedValue([])
  const view = mountView()
  const profile = useProfileStore()
  expect(view.find('img.sport-portrait').exists()).toBe(false)
  profile.$patch({ required: { gender: 'Female' } })
  await nextTick()
  expect(view.get('.sport-portrait').attributes('src')).toContain('running-woman.webp')
  await view.setProps({ sport: 'Pilates', title: 'Pilates', slug: 'pilates' })
  profile.$patch({ required: { gender: 'Male' } })
  await nextTick()
  expect(view.get('.sport-portrait').attributes('src')).toContain('pilates-man.webp')
  view.unmount()
})
