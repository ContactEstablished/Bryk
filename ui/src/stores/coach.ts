import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { ApiError } from '@/services/api'
import { applyReview, getLatestReview, runReview, undoReview } from '@/services/coach'
import type { CoachDecision, CoachReview } from '@/types/coach'

export function coachErrorMessage(e: unknown): string {
  if (e instanceof ApiError) {
    const body = e.body as { error?: string } | null
    if (body?.error) return body.error
    return `The coach request failed (${e.status}).`
  }
  return e instanceof Error ? e.message : 'Something went wrong.'
}

export const useCoachStore = defineStore('coach', () => {
  const review = ref<CoachReview | null>(null)
  const loaded = ref(false)
  const loading = ref(false)
  const running = ref(false)
  const applying = ref(false)
  const error = ref<string | null>(null)
  // Per-proposal Accept/Reject, kept client-side until Apply.
  const decisions = ref<Record<string, CoachDecision>>({})

  const isApplied = computed(() => review.value?.status === 'applied')

  const acceptedIds = computed<string[]>(() => {
    if (!review.value) return []
    if (isApplied.value) return review.value.appliedProposalIds
    return review.value.proposals.filter((p) => decisions.value[p.id] === 'accepted').map((p) => p.id)
  })

  const pendingCount = computed(() => {
    if (!review.value || isApplied.value || running.value) return 0
    return review.value.proposals.filter((p) => !decisions.value[p.id]).length
  })

  async function load(force = false) {
    if ((loaded.value && !force) || loading.value) return
    loading.value = true
    error.value = null
    try {
      review.value = await getLatestReview()
      loaded.value = true
    } catch (e) {
      error.value = coachErrorMessage(e)
    } finally {
      loading.value = false
    }
  }

  async function run() {
    if (running.value) return
    running.value = true
    error.value = null
    try {
      review.value = await runReview()
      decisions.value = {}
      loaded.value = true
    } catch (e) {
      error.value = coachErrorMessage(e)
    } finally {
      running.value = false
    }
  }

  function decide(id: string, decision: CoachDecision | null) {
    const next = { ...decisions.value }
    if (decision) next[id] = decision
    else delete next[id]
    decisions.value = next
  }

  function acceptAll() {
    if (!review.value) return
    const next = { ...decisions.value }
    for (const p of review.value.proposals) if (!next[p.id]) next[p.id] = 'accepted'
    decisions.value = next
  }

  async function apply() {
    if (!review.value || isApplied.value || acceptedIds.value.length === 0 || applying.value) return
    applying.value = true
    error.value = null
    try {
      review.value = await applyReview(acceptedIds.value)
    } catch (e) {
      error.value = coachErrorMessage(e)
    } finally {
      applying.value = false
    }
  }

  async function undo() {
    if (!review.value || !isApplied.value || applying.value) return
    applying.value = true
    error.value = null
    try {
      const keep = review.value.appliedProposalIds
      review.value = await undoReview()
      // Re-open with the same choices so the athlete can tweak and re-apply.
      decisions.value = Object.fromEntries(keep.map((id) => [id, 'accepted' as const]))
    } catch (e) {
      error.value = coachErrorMessage(e)
    } finally {
      applying.value = false
    }
  }

  return {
    review, loaded, loading, running, applying, error, decisions,
    isApplied, acceptedIds, pendingCount,
    load, run, decide, acceptAll, apply, undo,
  }
})
