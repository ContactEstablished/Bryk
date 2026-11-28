import { apiFetch } from '@/services/api'
import type { CoachReview } from '@/types/coach'

// null when no review has been run yet (204).
export function getLatestReview(): Promise<CoachReview | null> {
  return apiFetch<CoachReview>('/coach/review')
}

async function post(path: string, body?: unknown): Promise<CoachReview> {
  const result = await apiFetch<CoachReview>(path, {
    method: 'POST',
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  if (result === null) throw new Error(`Unexpected empty response from POST ${path}`)
  return result
}

// Calls the model: typically 5–15 s. A model failure is a 502 with a readable `error`.
export const runReview = () => post('/coach/review')
export const applyReview = (proposalIds: string[]) => post('/coach/review/apply', { proposalIds })
export const undoReview = () => post('/coach/review/undo')
