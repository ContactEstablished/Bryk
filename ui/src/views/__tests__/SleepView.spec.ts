import { flushPromises, mount } from '@vue/test-utils'
import { describe, expect, it, vi } from 'vitest'
import SleepView from '../SleepView.vue'
import { apiFetch } from '@/services/api'
import { duration, sessionStamp, sleepWeek, timeAsleep, type WhoopSleep } from '@/lib/whoopSleep'

vi.mock('@/services/api', async original => ({
  ...await original<typeof import('@/services/api')>(), apiFetch: vi.fn(),
}))
const night: WhoopSleep = {
  id: 'night', nap: false, start: '2026-12-01T03:00:00Z', end: '2026-12-01T10:00:00Z',
  timezoneOffset: '-05:00', scoreState: 'SCORED', score: { sleepPerformancePercentage: 85, stageSummary: {
    totalLightSleepTimeMilli: 14400000, totalSlowWaveSleepTimeMilli: 3600000, totalRemSleepTimeMilli: 3600000,
    totalAwakeTimeMilli: 1800000, totalNoDataTimeMilli: 1800000, totalInBedTimeMilli: 25200000,
    sleepCycleCount: 4, disturbanceCount: 0,
  } },
}

describe('Sleep view', () => {
  it('charts scored main sleep by local wake date, retaining measured zeros and leaving gaps', () => {
    const localNight = { ...night, start: '2026-11-30T19:00:00Z', end: '2026-12-01T02:00:00Z' }
    const week = sleepWeek([localNight, { ...night, nap: true }, { ...night, scoreState: 'PENDING_SCORE' }], '2026-12-01')
    expect(week).toHaveLength(7)
    expect(week[5].date).toBe('2026-11-30')
    expect(week[5].stages).toBe(night.score!.stageSummary)
    expect(week[6].stages).toBeUndefined()
  })
  it('shows measured sleep separately from awake and missing time and lets the athlete select a nap', async () => {
    vi.mocked(apiFetch).mockResolvedValueOnce([night, { ...night, id: 'nap', nap: true,
      end: '2026-12-01T14:00:00Z', scoreState: 'PENDING_SCORE', score: null }])
    const wrapper = mount(SleepView, { global: { stubs: { AppShell: { template: '<main><slot /></main>' } } } })
    await flushPromises()
    expect(wrapper.text()).toContain('6h 0m')
    expect(wrapper.text()).toContain('57.1%')
    expect(wrapper.text()).toMatch(/Disturbances\s*0/)
    expect(wrapper.text()).toMatch(/No data\s*30m/)
    await wrapper.get('select').setValue('nap')
    expect(wrapper.text()).toContain('WHOOP is still scoring')
    expect(wrapper.text()).not.toContain('6h 0m')
  })
  it('distinguishes missing from measured zero and uses the recording offset across midnight', () => {
    expect(timeAsleep({ ...night.score!.stageSummary!, totalRemSleepTimeMilli: null })).toBeNull()
    expect(duration(undefined)).toBe('—')
    expect(duration(0)).toBe('0m')
    expect(sessionStamp(night.start, '-05:00', { day: 'numeric' })).toBe('30')
  })
})
