import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import WhoopStrainCard from '../WhoopStrainCard.vue'
import { getWhoopStatus } from '@/services/connections'
import { getWellnessRange } from '@/services/wellness'

vi.mock('@/services/connections', () => ({ getWhoopStatus: vi.fn() }))
vi.mock('@/services/wellness', () => ({ getWellnessRange: vi.fn() }))

describe('WHOOP day strain', () => {
  beforeEach(() => {
    vi.resetAllMocks()
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date(2026, 10, 30, 12))
  })
  afterEach(() => vi.useRealTimers())

  async function render(connected: boolean) {
    vi.mocked(getWhoopStatus).mockResolvedValue({ configured: true, connected,
      accountName: null, scope: null, accessTokenExpiresAtUtc: null, statusMessage: null })
    const wrapper = mount(WhoopStrainCard, { props: { days: 30 }, global: { stubs: { RouterLink: true } } })
    await flushPromises()
    return wrapper
  }

  it('hides scores and skips the history request when disconnected', async () => {
    expect((await render(false)).find('section').exists()).toBe(false)
    expect(getWellnessRange).not.toHaveBeenCalled()
  })

  it('averages only recorded days and dates a stale reading accurately', async () => {
    const row = { id: 'id', sleepHours: null, sleepQuality: null, restingHr: null,
      weightKg: null, soreness: null, hrvMs: null, notes: null }
    vi.mocked(getWellnessRange).mockResolvedValue([
      { ...row, date: '2026-11-26', whoopDayStrain: 0 },
      { ...row, date: '2026-11-28', whoopDayStrain: 12.4 },
      { ...row, date: '2026-11-30', whoopDayStrain: null },
    ])
    const card = await render(true)
    expect(getWellnessRange).toHaveBeenCalledWith('2026-11-01', '2026-11-30')
    expect(card.text()).toContain('Average 6.2 · 2 scored days')
    expect(card.text()).toContain('Latest')
    expect(card.findAll('tbody tr')).toHaveLength(2)
    expect(card.findAll('tbody tr')[1].text()).toContain('0.0')
  })
})
