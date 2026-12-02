import type { RouteLocationNormalized } from 'vue-router'
import type { WorkoutResponse } from '@/types/training'

export const activityTabs = [
  { slug: 'running', title: 'Running', sport: 'Run' },
  { slug: 'cycling', title: 'Cycling', sport: 'Bike' },
  { slug: 'swimming', title: 'Swimming', sport: 'Swim' },
  { slug: 'strength-training', title: 'Strength Training', sport: 'Strength' },
  { slug: 'yoga', title: 'Yoga', sport: 'Yoga' },
  { slug: 'pilates', title: 'Pilates', sport: 'Pilates' },
  { slug: 'walking', title: 'Walking', sport: 'Walking' },
] as const

export const workoutTabs = [
  { label: 'History', to: '/workouts' },
  { label: 'Rowing', to: '/workouts/rowing' },
  ...activityTabs.map(tab => ({ label: tab.title, to: '/workouts/' + tab.slug })),
]

// Less common sports get the same overview when opened from History.
export const additionalActivityTabs = [
  { slug: 'triathlon', title: 'Triathlon', sport: 'Triathlon' },
  { slug: 'skierg', title: 'SkiErg', sport: 'SkiErg' },
] as const

export function workoutLocation(w: Pick<WorkoutResponse, 'id' | 'sport' | 'completedDate'>) {
  const tab = [...activityTabs, ...additionalActivityTabs].find(t => t.sport === w.sport)
  const slug = w.sport === 'Rowing' ? 'rowing' : tab?.slug
  if (!slug) throw new Error('Unknown workout sport')
  return { path: '/workouts/' + slug, query: { workout: w.id, date: w.completedDate } }
}

export function selectionProps(route: RouteLocationNormalized) {
  const { workout, date } = route.query
  return {
    requestedId: typeof workout === 'string' ? workout : '',
    requestedDate: typeof date === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(date) && Number.isFinite(Date.parse(date)) ? date : '',
  }
}
