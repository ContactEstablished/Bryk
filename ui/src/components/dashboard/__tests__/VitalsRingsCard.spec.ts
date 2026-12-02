import { describe, expect, it } from 'vitest'
import { mount, RouterLinkStub } from '@vue/test-utils'
import { createTestingPinia } from '@pinia/testing'
import VitalsRingsCard from '@/components/dashboard/VitalsRingsCard.vue'
import type { WellnessDailyPoint } from '@/types/wellness'

function point(overrides: Partial<WellnessDailyPoint>): WellnessDailyPoint {
  return {
    date: '2026-11-27',
    sleepHours: null,
    sleepQuality: null,
    restingHr: null,
    weightKg: null,
    soreness: null,
    hrvMs: null,
    ...overrides,
  }
}

function mountCard(days: WellnessDailyPoint[], calorieAvg: number | null = 2700) {
  return mount(VitalsRingsCard, {
    global: {
      plugins: [
        createTestingPinia({
          createSpy: () => () => {},
          initialState: { wellness: { summary: { days, caloriesBurned: { average: calorieAvg } } } },
        }),
      ],
      stubs: { RouterLink: RouterLinkStub },
    },
  })
}

const dash = (w: ReturnType<typeof mountCard>, key: string) =>
  Number(w.get(`[data-testid="arc-${key}"]`).attributes('stroke-dasharray')!.split(' ')[0])

describe('VitalsRingsCard', () => {
  it('draws the three arcs from the latest day and centres average HR', () => {
    const w = mountCard([
      point({ date: '2026-11-26', sleepScore: 90, steps: 20000 }),
      point({ sleepScore: 74, caloriesBurned: 1120, steps: 3410, avgHr: 64, restingHr: 50, sleepHours: 7.25 }),
    ])
    expect(dash(w, 'sleep')).toBeCloseTo(74)
    expect(dash(w, 'calories')).toBeCloseTo(41.48, 1)
    expect(dash(w, 'steps')).toBeCloseTo(34.1)
    expect(w.text()).toContain('64')
    expect(w.text()).toContain('avg bpm')
    expect(w.text()).toContain('74 / 100')
    expect(w.text()).toContain('1,120 / 2,700')
    expect(w.text()).toContain('3,410 / 10,000')
    expect(w.text()).toContain('50 bpm')
  })

  it('clamps arcs at 100% but reports the real value', () => {
    const w = mountCard([point({ steps: 23456 })])
    expect(dash(w, 'steps')).toBe(100)
    expect(w.text()).toContain('23,456 / 10,000')
  })

  it('shows missing values as unavailable and draws no arc, unlike a measured zero', () => {
    const w = mountCard([point({ steps: 0, sleepScore: null, avgHr: 61 })], null)
    expect(w.find('[data-testid="arc-sleep"]').exists()).toBe(false)
    expect(w.find('[data-testid="arc-steps"]').exists()).toBe(false)
    expect(w.find('[data-testid="arc-calories"]').exists()).toBe(false)
    expect(w.text()).toContain('0 / 10,000')
    expect(w.text()).toContain('—')
  })

  it('asks for a wearable when there is no device data', () => {
    const w = mountCard([point({ restingHr: 50 })])
    expect(w.text()).toContain('Connect a wearable')
  })
})
