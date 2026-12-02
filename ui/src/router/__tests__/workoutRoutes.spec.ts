import { expect, it, vi } from 'vitest'
import router from '@/router'
import { getWorkout } from '@/services/training'
vi.mock('@/services/training', async original => ({
  ...await original<typeof import('@/services/training')>(), getWorkout: vi.fn(),
}))
import { activityTabs, workoutTabs, workoutLocation } from '@/lib/workoutTabs'

it('resolves the workout navigation, legacy ERG2 links and individual workouts separately', async () => {
  expect(workoutTabs.map(tab => tab.label)).toEqual([
    'History', 'Rowing', 'Running', 'Cycling', 'Swimming', 'Strength Training', 'Yoga', 'Pilates', 'Walking',
  ])
  for (const tab of activityTabs) {
    const route = router.resolve('/workouts/' + tab.slug)
    expect(route.name).toBe('workouts-' + tab.slug)
  }
  await router.push('/workouts/erg2')
  expect(router.currentRoute.value.path).toBe('/workouts/rowing')
  const w = { id: 'a-workout-id', sport: 'Rowing' as const, completedDate: '2024-01-01' }
  vi.mocked(getWorkout).mockResolvedValue(w as Awaited<ReturnType<typeof getWorkout>>)
  await router.push('/workouts/' + w.id)
  expect(router.currentRoute.value).toMatchObject(workoutLocation(w))
  vi.mocked(getWorkout).mockRejectedValue(new Error())
  await router.push('/workouts/missing')
  expect(router.currentRoute.value).toMatchObject({ name: 'workouts', query: { unavailable: 'missing' } })
})
