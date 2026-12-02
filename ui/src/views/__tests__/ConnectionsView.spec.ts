import { flushPromises, mount } from '@vue/test-utils'
import { expect, it, vi } from 'vitest'
import ConnectionsView from '../ConnectionsView.vue'
import { disconnectConcept2, disconnectGarmin, disconnectWhoop, getConcept2Status, getConnections, getWhoopStatus, syncConcept2 } from '@/services/connections'

vi.mock('vue-router', () => ({
  useRoute: () => ({ query: {} }),
  useRouter: () => ({ replace: vi.fn() }),
}))
vi.mock('@/services/connections', async original => ({
  ...await original<typeof import('@/services/connections')>(),
  getConcept2Status: vi.fn().mockResolvedValue(null), syncConcept2: vi.fn(), disconnectConcept2: vi.fn(),
  getConnections: vi.fn(), getWhoopStatus: vi.fn(), disconnectGarmin: vi.fn(), disconnectWhoop: vi.fn(),
}))

it('puts Disconnect in the Connect slot until WHOOP is successfully disconnected', async () => {
  vi.mocked(getConnections).mockResolvedValue({ providers: [{
    key: 'whoop', name: 'WHOOP', category: 'Recovery', description: '', dataTypes: [],
    status: 'coming_soon', accountName: null, lastSyncedAtUtc: null, importedActivities: 0, statusMessage: null,
  }] })
  const status = { configured: true, connected: true, accountName: null, scope: null,
    accessTokenExpiresAtUtc: null, statusMessage: null }
  vi.mocked(getWhoopStatus).mockResolvedValueOnce(status).mockResolvedValue({ ...status, connected: false })
  vi.mocked(disconnectWhoop).mockRejectedValueOnce(new Error('Offline')).mockResolvedValueOnce(undefined)

  const wrapper = mount(ConnectionsView, { global: { stubs: { AppShell: { template: '<main><slot /></main>' } } } })
  await flushPromises()
  const card = wrapper.get('[data-testid="provider-whoop"]')
  const actions = () => card.findAll('button').map(button => button.text())
  expect(actions()).toEqual(['Disconnect', 'Sync last 7 days'])
  await card.get('[data-testid="whoop-disconnect"]').trigger('click')
  await flushPromises()
  expect(actions()).toEqual(['Disconnect', 'Sync last 7 days'])
  expect(wrapper.text()).toContain('Could not disconnect WHOOP.')
  await card.get('[data-testid="whoop-disconnect"]').trigger('click')
  await flushPromises()
  expect(actions()).toEqual(['Connect'])
  expect(card.get('button').attributes('disabled')).toBeUndefined()
})

it('enables Concept2 only when configured and syncs a linked Logbook', async () => {
  vi.mocked(getConnections).mockResolvedValue({ providers: [{
    key: 'concept2', name: 'Concept2 Logbook', category: 'Device', description: '', dataTypes: [],
    status: 'available', accountName: null, lastSyncedAtUtc: null, importedActivities: 0, statusMessage: null,
  }] })
  const options = { global: { stubs: { AppShell: { template: '<main><slot /></main>' }, RouterLink: true } } }
  vi.mocked(getConcept2Status).mockResolvedValue({ configured: false, connected: false })
  const unconfigured = mount(ConnectionsView, options)
  await flushPromises()
  expect(unconfigured.get('[data-testid="concept2-connect"]').attributes('disabled')).toBeDefined()
  unconfigured.unmount()
  vi.mocked(getConcept2Status).mockResolvedValue({ configured: true, connected: true })
  vi.mocked(syncConcept2).mockResolvedValue({ provider: 'concept2', from: '2026-11-25', to: '2026-12-01',
    imported: 2, skipped: 1, failed: 0, activities: [] })
  const linked = mount(ConnectionsView, options)
  await flushPromises()
  await linked.get('[data-testid="concept2-sync"]').trigger('click')
  await flushPromises()
  expect(linked.text()).toContain('2 imported · 1 already in Bryk')
  vi.mocked(getConcept2Status).mockResolvedValue({ configured: true, connected: false })
  await linked.get('[data-testid="concept2-disconnect"]').trigger('click')
  await flushPromises()
  expect(disconnectConcept2).toHaveBeenCalledOnce()
  expect(linked.get('[data-testid="concept2-connect"]').attributes('disabled')).toBeUndefined()
})

it('disconnects Garmin and returns to its existing setup flow', async () => {
  const garmin = { key: 'garmin', name: 'Garmin Connect', category: 'Device', description: '', dataTypes: [],
    accountName: null, lastSyncedAtUtc: null, importedActivities: 0, statusMessage: null }
  vi.mocked(getConnections)
    .mockResolvedValueOnce({ providers: [{ ...garmin, status: 'connected' }] })
    .mockResolvedValue({ providers: [{ ...garmin, status: 'available' }] })
  vi.mocked(disconnectGarmin).mockRejectedValueOnce(new Error('Offline')).mockResolvedValueOnce(undefined)
  const wrapper = mount(ConnectionsView, { global: { stubs: { AppShell: { template: '<main><slot /></main>' } } } })
  await flushPromises()
  const card = wrapper.get('[data-testid="provider-garmin"]')
  expect(card.findAll('button').map(b => b.text())).toEqual(['Disconnect', 'Sync last 7 days'])
  await card.get('[data-testid="garmin-disconnect"]').trigger('click')
  await flushPromises()
  expect(card.text()).toContain('Could not disconnect Garmin.')
  await card.get('[data-testid="garmin-disconnect"]').trigger('click')
  await flushPromises()
  expect(card.find('[data-testid="garmin-sync"]').exists()).toBe(false)
  await card.get('[data-testid="garmin-connect"]').trigger('click')
  expect(card.text()).toContain('One-time Garmin sign-in')
  expect(card.text()).toContain('Connect-Garmin.ps1')
})
