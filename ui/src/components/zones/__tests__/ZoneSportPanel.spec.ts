import { describe, expect, it, vi } from 'vitest'
import { mount, flushPromises } from '@vue/test-utils'
import { createTestingPinia } from '@pinia/testing'
import ZoneSportPanel from '@/components/zones/ZoneSportPanel.vue'
import { useZonesStore } from '@/stores/zones'
import type { SportZoneSettingsDto, UnitSystem } from '@/types/zones'

vi.mock('@/services/zones', () => ({
  getHrTimeInZone: vi.fn().mockResolvedValue({
    sport: 'Run',
    days: 90,
    workouts: 10,
    totalSeconds: 36000,
    zones: [
      { zone: 1, seconds: 25200 },
      { zone: 2, seconds: 3600 },
      { zone: 3, seconds: 3600 },
      { zone: 4, seconds: 3600 },
      { zone: 5, seconds: 0 },
    ],
  }),
}))

const set = (over: Partial<SportZoneSettingsDto['sets'][number]>) => ({
  threshold: 170,
  thresholdUpdatedOn: '2026-11-02',
  thresholdSource: '30-min test',
  thresholdMin: 120,
  thresholdMax: 200,
  optional: false,
  zoneCount: 5,
  boundaries: [0.85, 0.9, 0.95, 1],
  defaultBoundaries: [0.85, 0.9, 0.95, 1],
  axisMin: 0.65,
  axisMax: 1.12,
  isCustomized: false,
  metric: 'Hr' as const,
  ...over,
})

function run(): SportZoneSettingsDto {
  return {
    sport: 'Run',
    isCustomized: false,
    sets: [
      set({ metric: 'Pace', threshold: 255, thresholdMin: 180, thresholdMax: 420, boundaries: [0.8, 0.8696, 0.9524, 1], defaultBoundaries: [0.8, 0.8696, 0.9524, 1], axisMin: 0.7 }),
      set({ metric: 'Hr' }),
    ],
  }
}

function bike(): SportZoneSettingsDto {
  return {
    sport: 'Bike',
    isCustomized: true,
    sets: [
      set({ metric: 'Power', threshold: 250, thresholdMin: 100, thresholdMax: 450, zoneCount: 7, boundaries: [0.56, 0.76, 0.912, 1.06, 1.2, 1.5], defaultBoundaries: [0.55, 0.75, 0.9, 1.05, 1.2, 1.5], axisMin: 0.3, axisMax: 1.8, isCustomized: true }),
      set({ metric: 'Hr', threshold: 165, boundaries: [0.81, 0.9, 0.94, 1], defaultBoundaries: [0.81, 0.9, 0.94, 1] }),
    ],
  }
}

function mountPanel(sport: SportZoneSettingsDto, units: UnitSystem = 'Metric') {
  createTestingPinia({ createSpy: vi.fn })
  const wrapper = mount(ZoneSportPanel, { props: { sport, units }, attachTo: document.body })
  return { wrapper, store: useZonesStore() }
}

describe('ZoneSportPanel', () => {
  it('formats pace thresholds and zones as m:ss, never raw seconds', async () => {
    const { wrapper } = mountPanel(run())
    await flushPromises()
    const text = wrapper.text()
    expect(text).toContain('4:15') // 255 s/km threshold
    expect(text).toContain('/km')
    expect(text).toContain('5:19 and slower') // Z1 = 255 / 0.8
    expect(text).toContain('faster than 4:15')
    expect(text).not.toContain('255')
    wrapper.unmount()
  })

  it('switches pace to /mi in imperial', () => {
    const { wrapper } = mountPanel(run(), 'Imperial')
    expect(wrapper.text()).toContain('/mi')
    expect(wrapper.text()).toContain('6:50') // 4:15/km × 1.609
    wrapper.unmount()
  })

  it('renders one row per zone, a dash for bike HR Z6–Z7 and the HR note', () => {
    const { wrapper } = mountPanel(bike())
    const rows = wrapper.findAll('[data-testid="zone-row"]')
    expect(rows).toHaveLength(7)
    expect(rows[5]!.text()).toContain('—')
    expect(wrapper.text()).toContain('Heart rate stops at Z5')
    expect(wrapper.find('[data-testid="customized-badge"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('shows the time-in-zone split and polarized share', async () => {
    const { wrapper } = mountPanel(run())
    await flushPromises()
    expect(wrapper.get('[data-testid="time-in-zone"]').text()).toContain('Run is at 80%')
    wrapper.unmount()
  })

  it('reset restores computed bounds; save sends thresholds and null for default bounds', async () => {
    const { wrapper, store } = mountPanel(bike())
    const reset = wrapper.findAll('button').find((b) => b.text().includes('Reset'))!
    await reset.trigger('click')
    expect(wrapper.find('[data-testid="customized-badge"]').exists()).toBe(false)

    await wrapper.get('[data-testid="save-zones"]').trigger('click')
    await flushPromises()
    expect(store.saveSettings).toHaveBeenCalledWith('Bike', {
      sets: [
        { metric: 'Power', threshold: 250, boundaries: null },
        { metric: 'Hr', threshold: 165, boundaries: null },
      ],
    })
    wrapper.unmount()
  })

  it('typing a boundary value converts it to a fraction of threshold', async () => {
    const { wrapper, store } = mountPanel(bike())
    const bar = wrapper.findAllComponents({ name: 'ZoneBoundaryBar' })[0]!
    await bar.get('[data-testid="handle-value-0"]').trigger('click')
    const input = bar.get('input')
    await input.setValue('150')
    await input.trigger('keydown', { key: 'Enter' })

    await wrapper.get('[data-testid="save-zones"]').trigger('click')
    await flushPromises()
    const req = vi.mocked(store.saveSettings).mock.calls[0]![1]
    expect(req.sets[0]!.boundaries![0]).toBeCloseTo(0.6, 3) // 150 W of 250
    wrapper.unmount()
  })
})
