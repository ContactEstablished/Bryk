import { flushPromises, mount } from '@vue/test-utils'
import { expect, it, vi } from 'vitest'
import ConnectionsView from '../ConnectionsView.vue'
import { disconnectWhoop, getConnections, getWhoopStatus } from '@/services/connections'

vi.mock('vue-router', () => ({
  useRoute: () => ({ query: {} }),
  useRouter: () => ({ replace: vi.fn() }),
}))
vi.mock('@/services/connections', async original => ({
  ...await original<typeof import('@/services/connections')>(),
  getConnections: vi.fn(), getWhoopStatus: vi.fn(), disconnectWhoop: vi.fn(),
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
