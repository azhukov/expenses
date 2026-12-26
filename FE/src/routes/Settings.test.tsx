import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { LedgerError } from '../api/client'
import { setSignInSession } from '../api/session'
import type { UnitView } from '../api/types'
import { HELD_TOKEN_KEY } from '../auth/heldToken'
import { SignIn } from '../auth/signIn'
import { SignInGate } from '../auth/SignInGate'
import { FakeGoogle, idToken } from '../test/signInFakes'

import { routes } from './routes'
import { Settings } from './Settings'

/**
 * The dictionary read and the alias writes are mocked at the call, not at the query hook: the
 * screen's own cache handling — refetching after a change — is part of what is specified here.
 */
vi.mock('../api/reads', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/reads')>()),
  listUnits: vi.fn(),
  countPurchases: vi.fn(),
  readMyAccount: vi.fn(),
}))
vi.mock('../api/writes', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/writes')>()),
  addUnitAlias: vi.fn(),
  removeUnitAlias: vi.fn(),
  clearLedger: vi.fn(),
}))

const { listUnits, countPurchases, readMyAccount } = await import('../api/reads')
const { addUnitAlias, removeUnitAlias, clearLedger } = await import('../api/writes')

const list = vi.mocked(listUnits)
const add = vi.mocked(addUnitAlias)
const remove = vi.mocked(removeUnitAlias)

function unit(code: string, name: string, symbol: string, aliases: string[]): UnitView {
  return { id: code.length, code, name, symbol, kind: 'Count', isActive: true, aliases }
}

const piece = unit('PCS', 'Piece', 'pcs', ['kd', 'kom'])
const pack = unit('PACK', 'Pack', 'pack', ['pak'])

function renderSettings() {
  const router = createMemoryRouter(
    [
      { path: '/settings', element: <Settings /> },
      { path: '/', element: <p>Home</p> },
    ],
    { initialEntries: ['/settings'] },
  )
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })

  return {
    client,
    ...render(
      <QueryClientProvider client={client}>
        <RouterProvider router={router} />
      </QueryClientProvider>,
    ),
  }
}

async function sectionOf(name: string) {
  return screen.findByRole('region', { name: new RegExp(`^${name}`, 'i') })
}

beforeEach(() => {
  list.mockResolvedValue([piece, pack])
  vi.mocked(countPurchases).mockResolvedValue(12)
  vi.mocked(readMyAccount).mockResolvedValue({
    email: 'owner@example.com',
    isAdmin: true,
    hasMcpKey: false,
    family: null,
  })
})

describe('The settings screen offers an MCP key panel', () => {
  it('shows the MCP key section, stating whether a key exists', async () => {
    renderSettings()

    const section = await sectionOf('MCP key')
    expect(await within(section).findByText(/no mcp key yet/i)).toBeInTheDocument()
    expect(within(section).getByRole('button', { name: /generate a key/i })).toBeInTheDocument()
  })
})

function clearAllControl() {
  return screen.findByRole('button', { name: /clear all/i })
}

afterEach(() => {
  vi.clearAllMocks()
})

describe('Unit aliases can be managed from the client', () => {
  it('lists each unit with its display name, its symbol and its aliases', async () => {
    renderSettings()

    const section = await sectionOf('Piece')
    expect(within(section).getByText('pcs')).toBeInTheDocument()
    expect(within(section).getByText('kom')).toBeInTheDocument()
    expect(within(section).getByText('kd')).toBeInTheDocument()
  })

  it('adds an alias and shows it once the ledger holds it', async () => {
    add.mockResolvedValue({ ...pack, aliases: ['kut', 'pak'] })
    renderSettings()
    const section = await sectionOf('Pack')

    list.mockResolvedValue([piece, { ...pack, aliases: ['kut', 'pak'] }])
    await userEvent.type(within(section).getByLabelText(/new alias for pack/i), 'kut')
    await userEvent.click(within(section).getByRole('button', { name: /add/i }))

    expect(add).toHaveBeenCalledWith('PACK', 'kut')
    expect(await within(section).findByText('kut')).toBeInTheDocument()
    expect(within(section).getByLabelText(/new alias for pack/i)).toHaveValue('')
  })

  it('removes an alias and no longer shows it', async () => {
    remove.mockResolvedValue()
    renderSettings()
    const section = await sectionOf('Piece')

    list.mockResolvedValue([{ ...piece, aliases: ['kom'] }, pack])
    await userEvent.click(within(section).getByRole('button', { name: /remove kd/i }))

    expect(remove).toHaveBeenCalledWith('PCS', 'kd')
    await waitFor(() => expect(within(section).queryByText('kd')).not.toBeInTheDocument())
  })

  it('reports a conflicting alias beside the unit it was added to', async () => {
    add.mockRejectedValue(
      new LedgerError("The alias 'kom' already belongs to Piece (PCS); remove it there first.", {
        code: 'unit_alias.conflict',
        status: 409,
      }),
    )
    renderSettings()
    const section = await sectionOf('Pack')

    await userEvent.type(within(section).getByLabelText(/new alias for pack/i), 'kom')
    await userEvent.click(within(section).getByRole('button', { name: /add/i }))

    expect(await within(section).findByRole('alert')).toHaveTextContent(/already belongs to piece/i)
    expect(within(await sectionOf('Piece')).getByText('kom')).toBeInTheDocument()
    expect(within(section).queryByText('kom')).not.toBeInTheDocument()
  })

  it('keeps the listing and what was typed when a change cannot reach the ledger', async () => {
    add.mockRejectedValue(new LedgerError('The ledger could not be reached.'))
    renderSettings()
    const section = await sectionOf('Pack')

    await userEvent.type(within(section).getByLabelText(/new alias for pack/i), 'kut')
    await userEvent.click(within(section).getByRole('button', { name: /add/i }))

    expect(await within(section).findByRole('alert')).toHaveTextContent(/could not be reached/i)
    expect(within(section).getByLabelText(/new alias for pack/i)).toHaveValue('kut')
    expect(within(await sectionOf('Piece')).getByText('kom')).toBeInTheDocument()
  })

  it('says so when the units cannot be read', async () => {
    list.mockRejectedValue(new LedgerError('The ledger could not be reached.'))
    renderSettings()

    expect(await screen.findByRole('alert')).toHaveTextContent(/could not be reached/i)
  })

  it('leads back to the home screen', async () => {
    renderSettings()

    await userEvent.click(await screen.findByRole('link', { name: /back/i }))

    expect(await screen.findByText('Home')).toBeInTheDocument()
  })
})

describe('The settings screen holds the units and the ledger', () => {
  it('is titled Settings, with a section for units and one for the ledger', async () => {
    renderSettings()

    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Units' })).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Ledger' })).toBeInTheDocument()
  })

  it('The former units address still leads there', async () => {
    const router = createMemoryRouter(routes, { initialEntries: ['/units'] })
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })

    render(
      <QueryClientProvider client={client}>
        <RouterProvider router={router} />
      </QueryClientProvider>,
    )

    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/settings')
  })
})

/**
 * Scenarios from browser-client: "The ledger can be cleared from the settings screen" and the
 * clearing scenarios of "Clearing is confirmed against the number of purchases", moved here from the
 * home screen's tests along with the control.
 */
describe('The ledger can be cleared from the settings screen', () => {
  it('The control is reachable from settings', async () => {
    renderSettings()

    const ledger = await screen.findByRole('region', { name: 'Ledger' })

    expect(within(ledger).getByRole('button', { name: /clear all/i })).toBeInTheDocument()
  })

  it('Activating the control deletes nothing', async () => {
    renderSettings()

    await userEvent.click(await clearAllControl())

    expect(screen.getByRole('alertdialog', { name: /clear all purchases/i })).toBeInTheDocument()
    expect(clearLedger).not.toHaveBeenCalled()
  })

  it('Nothing to clear', async () => {
    vi.mocked(countPurchases).mockResolvedValue(0)
    renderSettings()

    await userEvent.click(await clearAllControl())

    const dialog = screen.getByRole('alertdialog')
    expect(await within(dialog).findByText(/nothing to clear/i)).toBeInTheDocument()
    expect(within(dialog).queryByRole('button', { name: /delete/i })).not.toBeInTheDocument()
  })

  it('Confirming clears the ledger: the confirmation closes and the purchases are re-read', async () => {
    vi.mocked(clearLedger).mockResolvedValue(12)
    const { client } = renderSettings()
    const invalidate = vi.spyOn(client, 'invalidateQueries')

    await userEvent.click(await clearAllControl())
    await userEvent.click(await screen.findByRole('button', { name: 'Delete 12 purchases' }))

    await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument())
    expect(clearLedger).toHaveBeenCalledWith(12)
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['purchases'] })
    expect(screen.getByRole('heading', { level: 1, name: 'Settings' })).toBeInTheDocument()
  })

  it('Cancelling changes nothing', async () => {
    renderSettings()

    await userEvent.click(await clearAllControl())
    await userEvent.click(screen.getByRole('button', { name: /cancel/i }))

    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(clearLedger).not.toHaveBeenCalled()
  })

  it('The count cannot be read: the units section stays usable', async () => {
    vi.mocked(countPurchases).mockRejectedValue(new LedgerError('The ledger could not be reached.'))
    renderSettings()

    await userEvent.click(await clearAllControl())

    const dialog = screen.getByRole('alertdialog')
    expect(await within(dialog).findByRole('alert')).toHaveTextContent(/could not be reached/i)
    expect(within(dialog).queryByRole('button', { name: /delete/i })).not.toBeInTheDocument()

    await userEvent.click(within(dialog).getByRole('button', { name: /cancel/i }))
    expect(within(await sectionOf('Pack')).getByLabelText(/new alias for pack/i)).toBeEnabled()
  })
})

describe('The user can see who is signed in and sign out', () => {
  function renderSignedIn(google: FakeGoogle) {
    const signIn = new SignIn('client.apps.googleusercontent.com', google)
    setSignInSession(signIn)
    google.issue(idToken('owner@example.com', Date.now() + 3_600_000))

    const router = createMemoryRouter([{ path: '/settings', element: <Settings /> }], {
      initialEntries: ['/settings'],
    })
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })

    render(
      <QueryClientProvider client={client}>
        <SignInGate signIn={signIn}>
          <RouterProvider router={router} />
        </SignInGate>
      </QueryClientProvider>,
    )

    return signIn
  }

  afterEach(() => {
    setSignInSession(null)
    localStorage.clear()
  })

  it('the signed-in account is shown', async () => {
    renderSignedIn(new FakeGoogle())

    const account = await sectionOf('Account')
    expect(within(account).getByText('owner@example.com')).toBeInTheDocument()
  })

  it('the account comes first', async () => {
    vi.mocked(readMyAccount).mockResolvedValue({
      email: 'owner@example.com',
      isAdmin: false,
      hasMcpKey: false,
      family: null,
    })
    list.mockResolvedValue([piece])
    renderSignedIn(new FakeGoogle())

    const headings = (await screen.findAllByRole('heading', { level: 2 })).map(
      heading => heading.textContent,
    )
    // The MCP key sits right after the account it belongs to (add-users); the account stays first.
    // The users section is an administrator's, and this one is not (add-users-screen).
    expect(headings).toEqual(['Account', 'MCP key', 'Units', 'Ledger'])
  })

  it('signing out returns to sign-in', async () => {
    const google = new FakeGoogle()
    renderSignedIn(google)

    await userEvent.click(await screen.findByRole('button', { name: /sign out/i }))

    expect(screen.getByRole('heading', { name: /sign in/i })).toBeInTheDocument()
    expect(localStorage.getItem(HELD_TOKEN_KEY)).toBeNull()
    expect(new SignIn('client.apps.googleusercontent.com', new FakeGoogle()).state().status).toBe(
      'signed-out',
    )
  })

  it('offers no account section where nobody signs in', async () => {
    renderSettings()

    await sectionOf('Units')
    expect(screen.queryByRole('region', { name: /^account/i })).not.toBeInTheDocument()
  })
})

describe('Administrators reach a users screen from settings', () => {
  it('An administrator is offered the users screen', async () => {
    renderSettings()

    const users = await sectionOf('Users')

    expect(within(users).getByRole('link', { name: /manage users/i })).toHaveAttribute(
      'href',
      '/settings/users',
    )
  })

  it('Another user is not offered it', async () => {
    vi.mocked(readMyAccount).mockResolvedValue({
      email: 'friend@example.com',
      isAdmin: false,
      hasMcpKey: false,
      family: null,
    })
    renderSettings()

    // The panel states this only once the account has been read.
    expect(await screen.findByText(/no mcp key yet/i)).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: /manage users/i })).not.toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Units' })).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Ledger' })).toBeInTheDocument()
  })
})
