import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { useCoachStore } from '@/stores/coach'
import * as service from '@/services/coach'
import { ApiError } from '@/services/api'
import type { CoachProposal, CoachReview } from '@/types/coach'

vi.mock('@/services/coach')

function proposal(id: string): CoachProposal {
  return {
    id,
    type: 'shorten',
    plannedWorkoutId: `w-${id}`,
    otherWorkoutId: null,
    title: `Change ${id}`,
    sessionTitle: 'Run — long',
    sport: 'Run',
    fromLabel: '85 min',
    toLabel: '75 min',
    newDate: null,
    newDurationMinutes: 75,
    loadDelta: -11,
    reason: 'Because.',
    evidence: [],
  }
}

function review(o: Partial<CoachReview> = {}): CoachReview {
  return {
    id: 'r1',
    generatedAtUtc: '2026-11-28T12:55:00Z',
    model: 'test',
    headline: 'Week is light so far.',
    summary: 'Summary.',
    evidence: {} as CoachReview['evidence'],
    planWeek: { from: '2026-11-30', to: '2026-12-06', plannedLoad: 0, sessions: [] },
    proposals: [proposal('p1'), proposal('p2'), proposal('p3')],
    status: 'open',
    appliedAtUtc: null,
    appliedProposalIds: [],
    canUndo: false,
    ...o,
  }
}

describe('useCoachStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.resetAllMocks()
  })

  it('loads the latest review once', async () => {
    vi.mocked(service.getLatestReview).mockResolvedValue(review())
    const s = useCoachStore()
    await s.load()
    await s.load()
    expect(service.getLatestReview).toHaveBeenCalledTimes(1)
    expect(s.pendingCount).toBe(3)
  })

  it('handles no review yet', async () => {
    vi.mocked(service.getLatestReview).mockResolvedValue(null)
    const s = useCoachStore()
    await s.load()
    expect(s.review).toBeNull()
    expect(s.loaded).toBe(true)
    expect(s.pendingCount).toBe(0)
  })

  it('tracks decisions and counts what is left to review', async () => {
    vi.mocked(service.getLatestReview).mockResolvedValue(review())
    const s = useCoachStore()
    await s.load()
    s.decide('p1', 'accepted')
    s.decide('p2', 'rejected')
    expect(s.acceptedIds).toEqual(['p1'])
    expect(s.pendingCount).toBe(1)
    s.decide('p2', null)
    expect(s.pendingCount).toBe(2)
    s.acceptAll()
    expect(s.acceptedIds).toEqual(['p1', 'p2', 'p3'])
  })

  it('applies only accepted proposals and clears the badge', async () => {
    vi.mocked(service.getLatestReview).mockResolvedValue(review())
    vi.mocked(service.applyReview).mockResolvedValue(
      review({ status: 'applied', appliedProposalIds: ['p1', 'p3'], canUndo: true }),
    )
    const s = useCoachStore()
    await s.load()
    s.decide('p1', 'accepted')
    s.decide('p3', 'accepted')
    await s.apply()
    expect(service.applyReview).toHaveBeenCalledWith(['p1', 'p3'])
    expect(s.isApplied).toBe(true)
    expect(s.acceptedIds).toEqual(['p1', 'p3'])
    expect(s.pendingCount).toBe(0)
  })

  it('does not call apply with nothing accepted', async () => {
    vi.mocked(service.getLatestReview).mockResolvedValue(review())
    const s = useCoachStore()
    await s.load()
    await s.apply()
    expect(service.applyReview).not.toHaveBeenCalled()
  })

  it('undo re-opens the review with the previous accepts', async () => {
    vi.mocked(service.getLatestReview).mockResolvedValue(
      review({ status: 'applied', appliedProposalIds: ['p2'], canUndo: true }),
    )
    vi.mocked(service.undoReview).mockResolvedValue(review())
    const s = useCoachStore()
    await s.load()
    await s.undo()
    expect(s.isApplied).toBe(false)
    expect(s.acceptedIds).toEqual(['p2'])
  })

  it('run replaces the review and resets decisions', async () => {
    vi.mocked(service.getLatestReview).mockResolvedValue(review())
    vi.mocked(service.runReview).mockResolvedValue(review({ id: 'r2', proposals: [proposal('p1')] }))
    const s = useCoachStore()
    await s.load()
    s.decide('p1', 'accepted')
    await s.run()
    expect(s.review?.id).toBe('r2')
    expect(s.acceptedIds).toEqual([])
    expect(s.running).toBe(false)
  })

  it('surfaces the API error message from a failed run', async () => {
    vi.mocked(service.runReview).mockRejectedValue(
      new ApiError(502, 'Bad Gateway', { error: 'The coach is busy right now. Try again in a minute.' }),
    )
    const s = useCoachStore()
    await s.run()
    expect(s.error).toBe('The coach is busy right now. Try again in a minute.')
    expect(s.running).toBe(false)
  })
})
