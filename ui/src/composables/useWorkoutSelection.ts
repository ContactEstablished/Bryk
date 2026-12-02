import { ref, watch, type Ref } from 'vue'
import { useRouter } from 'vue-router'
import { addDays } from '@/lib/coachPreview'

export interface WorkoutSelectionProps {
  requestedId?: string
  requestedDate?: string
}

export function useWorkoutSelection(props: WorkoutSelectionProps, end: Ref<string>, period: Ref<number>) {
  const router = useRouter()
  const workoutId = ref('')
  watch(() => [props.requestedId, props.requestedDate] as const, ([id, date]) => {
    workoutId.value = id ?? ''
    if (id && date && (date > end.value || date < addDays(end.value, 1 - period.value))) end.value = date
  }, { immediate: true })

  function chooseWorkout(id: string, date: string) {
    workoutId.value = id
    if (router) void router.replace({ path: router.currentRoute.value.path, query: { workout: id, date } })
  }
  function clearSelection() {
    workoutId.value = ''
    if (router && router.currentRoute.value.query.workout) void router.replace({ path: router.currentRoute.value.path })
  }
  return { workoutId, chooseWorkout, clearSelection }
}
