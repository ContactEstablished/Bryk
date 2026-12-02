import { describe, expect, it, vi } from 'vitest'
import { mount, RouterLinkStub } from '@vue/test-utils'
import { createTestingPinia } from '@pinia/testing'
import CoachTeaserCard from '@/components/dashboard/CoachTeaserCard.vue'
import type { CoachReview } from '@/types/coach'

vi.mock('vue-router', () => ({ useRouter: () => ({ push: vi.fn() }) }))

function review(o: Partial<CoachReview> = {}): CoachReview {
  return {
    id: 'r1',
    generatedAtUtc: '2026-11-28T12:55:00Z',
    model: 'anthropic/claude-haiku-5.5',
    headline: 'Solid base, careful week.',
    summary: 'Summary.',
    evidence: {} as CoachReview['evidence'],
    planWeek: { from: '2026-11-30', to: '2026-12-06', plannedLoad: 0, sessions: [] },
    proposals: [],
    status: 'open',
    appliedAtUtc: null,
    appliedProposalIds: [],
    canUndo: false,
    ...o,
  }
}

function mountCard(r: CoachReview | null) {
  return mount(CoachTeaserCard, {
    global: {
      plugins: [createTestingPinia({ createSpy: () => () => {}, initialState: { coach: { review: r, loaded: true } } })],
      stubs: { RouterLink: RouterLinkStub },
    },
  })
}

describe('CoachTeaserCard', () => {
  it('shows the analysis overview with a read-more link to the Coach page', () => {
    const w = mountCard(
      review({
        analysis: { overview: 'You completed five of six sessions.', strengths: [], workOn: [], recoveryCall: 'steady', recovery: '', raceOutlook: null },
      }),
    )
    expect(w.get('[data-testid="coach-teaser-excerpt"]').text()).toBe('You completed five of six sessions.')
    expect(w.getComponent(RouterLinkStub).props('to')).toEqual({ name: 'coach', hash: '#analysis' })
  })

  it('falls back to the headline alone for a review written before the analysis existed', () => {
    const w = mountCard(review())
    expect(w.text()).toContain('Solid base, careful week.')
    expect(w.find('[data-testid="coach-teaser-excerpt"]').exists()).toBe(false)
    expect(w.find('[data-testid="coach-teaser-more"]').exists()).toBe(false)
  })
})
