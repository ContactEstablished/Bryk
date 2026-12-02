import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, RouterLinkStub } from '@vue/test-utils'
import { createTestingPinia } from '@pinia/testing'
import PrimaryGoalCard from '@/components/dashboard/PrimaryGoalCard.vue'
import type { EventResponse, ProfileGoalsResponse, RaceReadinessResponse } from '@/types/profile'

const getEventReadiness = vi.fn()
vi.mock('@/services/events', () => ({ getEventReadiness: (id: string) => getEventReadiness(id) }))

function makeEvent(overrides: Partial<EventResponse> & { id: string }): EventResponse {
  return {
    name: 'Event',
    eventDate: '2099-01-01',
    sport: 'Run',
    triathlonDistance: null,
    customDistanceName: null,
    priority: 'B',
    notes: null,
    ...overrides,
  }
}

const halfReadiness: RaceReadinessResponse = {
  eventId: 'a',
  windowDays: 42,
  unitSystem: 'Metric',
  legs: [
    { sport: 'Swim', raceMeters: 1900, targetMeters: 1900, longestMeters: 2750, longestDate: '2026-11-04', readiness: 1.447 },
    { sport: 'Bike', raceMeters: 90000, targetMeters: 90000, longestMeters: 81576, longestDate: '2026-11-07', readiness: 0.906 },
    { sport: 'Run', raceMeters: 21100, targetMeters: 18000, longestMeters: 17129, longestDate: '2026-11-22', readiness: 0.952 },
  ],
}

function mountCard(events: EventResponse[]) {
  const goals: ProfileGoalsResponse = { events, goals: [] }
  return mount(PrimaryGoalCard, {
    global: {
      plugins: [createTestingPinia({ createSpy: () => () => {}, initialState: { profile: { goals } } })],
      stubs: { RouterLink: RouterLinkStub },
    },
    attachTo: document.body,
  })
}

const utcToday = () => {
  const now = new Date()
  return [now.getUTCFullYear(), String(now.getUTCMonth() + 1).padStart(2, '0'), String(now.getUTCDate()).padStart(2, '0')].join('-')
}

describe('PrimaryGoalCard', () => {
  beforeEach(() => {
    getEventReadiness.mockReset()
    getEventReadiness.mockResolvedValue(halfReadiness)
  })

  it('picks the highest-priority upcoming event (priority trumps proximity)', () => {
    const wrapper = mountCard([
      makeEvent({ id: 'b', name: 'Local 10k', priority: 'B', eventDate: '2099-02-01' }),
      makeEvent({ id: 'a', name: 'Boston Marathon', priority: 'A', eventDate: '2099-09-01' }),
    ])
    expect(wrapper.text()).toContain('Boston Marathon')
    expect(wrapper.text()).toContain('A race')
    expect(wrapper.text()).not.toContain('Local 10k')
    expect(getEventReadiness).toHaveBeenCalledWith('a')
    wrapper.unmount()
  })

  it('excludes past events', () => {
    const wrapper = mountCard([
      makeEvent({ id: 'past', name: 'Old Race', priority: 'A', eventDate: '2000-01-01' }),
      makeEvent({ id: 'future', name: 'Next Race', priority: 'C', eventDate: '2099-05-01' }),
    ])
    expect(wrapper.text()).toContain('Next Race')
    expect(wrapper.text()).not.toContain('Old Race')
    wrapper.unmount()
  })

  it('shows a day countdown and one readiness bar per discipline, clamped at 100%', async () => {
    const wrapper = mountCard([makeEvent({ id: 'a', name: 'Desert Sun 70.3', priority: 'A', eventDate: '2099-09-01' })])
    await flushPromises()

    expect(wrapper.text()).toContain('days to go')
    const swim = wrapper.get('[data-testid="readiness-Swim"]')
    expect(swim.text()).toContain('2.8 / 1.9 km')
    expect(swim.text()).toContain('145%')
    expect(swim.get('[role="progressbar"]').attributes('aria-valuenow')).toBe('100')

    const bike = wrapper.get('[data-testid="readiness-Bike"]')
    expect(bike.text()).toContain('81.6 / 90 km')
    expect(bike.text()).toContain('91%')

    expect(wrapper.get('[data-testid="readiness-Run"]').text()).toContain('17.1 / 18 km')
    expect(wrapper.text()).toContain('Run target 18 km (race 21.1)')
    wrapper.unmount()
  })

  it('converts to miles and yards for an imperial athlete', async () => {
    getEventReadiness.mockResolvedValue({ ...halfReadiness, unitSystem: 'Imperial' })
    const wrapper = mountCard([makeEvent({ id: 'a', priority: 'A' })])
    await flushPromises()
    expect(wrapper.get('[data-testid="readiness-Bike"]').text()).toContain('50.7 / 55.9 mi')
    expect(wrapper.get('[data-testid="readiness-Swim"]').text()).toContain('3,007 / 2,078 yd')
    wrapper.unmount()
  })

  it('asks for the race distance when readiness has no legs', async () => {
    getEventReadiness.mockResolvedValue({ ...halfReadiness, legs: [] })
    const wrapper = mountCard([makeEvent({ id: 'a', priority: 'A' })])
    await flushPromises()
    expect(wrapper.text()).toContain('Add the race distance to see readiness.')
    wrapper.unmount()
  })

  it('renders "Today" for a same-day event', () => {
    const wrapper = mountCard([makeEvent({ id: 'race', name: 'Race Day', priority: 'A', eventDate: utcToday() })])
    expect(wrapper.text()).toContain('Today')
    expect(wrapper.text()).not.toContain('days to go')
    wrapper.unmount()
  })

  it('renders the empty state with an Add-a-race link when there are no upcoming events', () => {
    const wrapper = mountCard([])
    expect(wrapper.text()).toContain('No upcoming race.')
    const link = wrapper.findAllComponents(RouterLinkStub).find((l) => l.text() === 'Add a race')
    expect(link?.props('to')).toBe('/goals')
    expect(getEventReadiness).not.toHaveBeenCalled()
    wrapper.unmount()
  })
})
