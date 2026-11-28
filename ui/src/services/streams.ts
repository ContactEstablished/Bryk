import { apiFetch } from '@/services/api'
import type { WorkoutStreamsResponse } from '@/types/streams'

export async function getWorkoutStreams(id: string): Promise<WorkoutStreamsResponse> {
  const result = await apiFetch<WorkoutStreamsResponse>(`/workouts/${id}/streams`)
  if (result === null) throw new Error(`Unexpected empty response from /workouts/${id}/streams`)
  return result
}
