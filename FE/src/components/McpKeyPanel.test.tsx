import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { McpKeyPanel } from './McpKeyPanel'

/**
 * Scenarios from browser-client (add-users): "The settings screen offers an MCP key panel", "A
 * generated key is shown once" and "A failed key generation is reported in the panel". The two
 * ledger calls are mocked at the call, so the panel's own handling of the account and the key is
 * what is specified here.
 */
vi.mock('../api/reads', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/reads')>()),
  readMyAccount: vi.fn(),
}))
vi.mock('../api/writes', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/writes')>()),
  regenerateMcpKey: vi.fn(),
}))

const { readMyAccount } = await import('../api/reads')
const { regenerateMcpKey } = await import('../api/writes')

const account = vi.mocked(readMyAccount)
const regenerate = vi.mocked(regenerateMcpKey)

const KEY = 'exk_9pQ2vXr4LmN7sT1uYw3zA5bC8dE0fG6hJ2kM4nP7qR'

function renderPanel(client = new QueryClient({ defaultOptions: { queries: { retry: false } } })) {
  return {
    client,
    ...render(
      <QueryClientProvider client={client}>
        <McpKeyPanel />
      </QueryClientProvider>,
    ),
  }
}

beforeEach(() => {
  account.mockResolvedValue({
    email: 'owner@example.com',
    isAdmin: true,
    hasMcpKey: false,
    family: null,
  })
})

afterEach(() => {
  vi.clearAllMocks()
  localStorage.clear()
  sessionStorage.clear()
})

describe('The settings screen offers an MCP key panel', () => {
  it('states that no key exists and offers to generate one', async () => {
    renderPanel()

    expect(await screen.findByText(/no mcp key yet/i)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /generate a key/i })).toBeInTheDocument()
  })

  it('asks before regenerating, saying the current key will stop working', async () => {
    account.mockResolvedValue({
      email: 'owner@example.com',
      isAdmin: true,
      hasMcpKey: true,
      family: null,
    })
    renderPanel()

    await userEvent.click(await screen.findByRole('button', { name: /regenerate/i }))

    const confirmation = await screen.findByRole('alertdialog')
    expect(confirmation).toHaveTextContent(/current key will stop working/i)
    expect(regenerate).not.toHaveBeenCalled()

    regenerate.mockResolvedValue({ key: KEY })
    await userEvent.click(screen.getByRole('button', { name: /^regenerate key$/i }))

    expect(regenerate).toHaveBeenCalledTimes(1)
    expect(await screen.findByText(KEY)).toBeInTheDocument()
  })

  it('cancelling the confirmation generates nothing', async () => {
    account.mockResolvedValue({
      email: 'owner@example.com',
      isAdmin: true,
      hasMcpKey: true,
      family: null,
    })
    renderPanel()

    await userEvent.click(await screen.findByRole('button', { name: /regenerate/i }))
    await userEvent.click(screen.getByRole('button', { name: /cancel/i }))

    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(regenerate).not.toHaveBeenCalled()
  })
})

describe('A generated key is shown once', () => {
  it('shows the new key, says it will not be shown again, and copies it', async () => {
    const user = userEvent.setup()
    regenerate.mockResolvedValue({ key: KEY })
    renderPanel()

    await user.click(await screen.findByRole('button', { name: /generate a key/i }))

    expect(await screen.findByText(KEY)).toBeInTheDocument()
    expect(screen.getByText(/will not be shown again/i)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /copy/i }))

    expect(await navigator.clipboard.readText()).toBe(KEY)
  })

  it('discards the key when the user leaves the screen and returns', async () => {
    regenerate.mockResolvedValue({ key: KEY })
    const first = renderPanel()
    await userEvent.click(await screen.findByRole('button', { name: /generate a key/i }))
    await screen.findByText(KEY)

    first.unmount()
    account.mockResolvedValue({
      email: 'owner@example.com',
      isAdmin: true,
      hasMcpKey: true,
      family: null,
    })
    renderPanel(first.client)

    expect(await screen.findByText(/an mcp key exists/i)).toBeInTheDocument()
    expect(screen.queryByText(KEY)).not.toBeInTheDocument()
  })

  it('keeps the key out of browser storage', async () => {
    regenerate.mockResolvedValue({ key: KEY })
    const { client } = renderPanel()

    await userEvent.click(await screen.findByRole('button', { name: /generate a key/i }))
    await screen.findByText(KEY)

    const stored = [
      ...Object.keys(localStorage).map(key => localStorage.getItem(key)),
      ...Object.keys(sessionStorage).map(key => sessionStorage.getItem(key)),
    ].join('\n')
    expect(stored).not.toContain(KEY)

    // Nor in the shared query cache, which outlives the panel.
    expect(
      JSON.stringify(
        client
          .getQueryCache()
          .getAll()
          .map(query => query.state.data),
      ),
    ).not.toContain(KEY)
  })
})

describe('A failed key generation is reported in the panel', () => {
  it('reports the failure and offers to try again', async () => {
    regenerate.mockRejectedValueOnce(new TypeError('Failed to fetch'))
    renderPanel()

    await userEvent.click(await screen.findByRole('button', { name: /generate a key/i }))

    expect(await screen.findByRole('alert')).toHaveTextContent(/could not be reached/i)

    regenerate.mockResolvedValue({ key: KEY })
    await userEvent.click(screen.getByRole('button', { name: /try again/i }))

    expect(await screen.findByText(KEY)).toBeInTheDocument()
  })
})
