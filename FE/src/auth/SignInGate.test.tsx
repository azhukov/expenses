import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, render, screen } from '@testing-library/react'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { setSignInSession } from '../api/session'
import { FakeGoogle, idToken } from '../test/signInFakes'

import { HELD_TOKEN_KEY } from './heldToken'
import { SignIn } from './signIn'
import { SignInGate } from './SignInGate'

/**
 * Scenarios from browser-client: "The client asks for sign-in before showing the ledger", "A token
 * is kept until it expires", "Leaving sign-in drops the ledger data held", "Sign-in is shared between open tabs".
 */

const HOUR = 3_600_000
const fetchMock = vi.fn()
let google: FakeGoogle

function startSignIn() {
  const signIn = new SignIn('client.apps.googleusercontent.com', google)
  setSignInSession(signIn)
  return signIn
}

function renderAt(path: string, signIn: SignIn | null, client = new QueryClient()) {
  const router = createMemoryRouter(
    [
      { path: '/', element: <p>Home screen</p> },
      { path: '/purchases/:id', element: <p>Purchase screen</p> },
    ],
    { initialEntries: [path] },
  )

  return render(
    <QueryClientProvider client={client}>
      <SignInGate signIn={signIn}>
        <RouterProvider router={router} />
      </SignInGate>
    </QueryClientProvider>,
  )
}

beforeEach(() => {
  google = new FakeGoogle()
  localStorage.clear()
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  fetchMock.mockReset()
  vi.unstubAllGlobals()
  setSignInSession(null)
  localStorage.clear()
})

describe('The client asks for sign-in before showing the ledger', () => {
  it('a first visit asks for sign-in', () => {
    renderAt('/', startSignIn())

    expect(screen.getByRole('heading', { name: /sign in/i })).toBeInTheDocument()
    expect(google.buttons).toHaveLength(1)
    expect(screen.queryByText('Home screen')).not.toBeInTheDocument()
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('signing in shows the requested screen', () => {
    renderAt('/purchases/7', startSignIn())

    act(() => google.issue(idToken('owner@example.com', Date.now() + HOUR)))

    expect(screen.getByText('Purchase screen')).toBeInTheDocument()
  })

  it('an account that is not allowed is told so', () => {
    const signIn = startSignIn()
    act(() => google.issue(idToken('someone@example.com', Date.now() + HOUR)))
    renderAt('/', signIn)

    act(() => signIn.forbidden())

    expect(screen.getByText(/someone@example\.com may not use this ledger/i)).toBeInTheDocument()
    expect(screen.getByText(/different account/i)).toBeInTheDocument()
    expect(google.buttons.length).toBeGreaterThan(0)
    expect(screen.queryByText('Home screen')).not.toBeInTheDocument()
  })

  it('without a client ID the ledger is shown with no sign-in step', () => {
    renderAt('/', null)

    expect(screen.getByText('Home screen')).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: /sign in/i })).not.toBeInTheDocument()
  })
})

describe('A token is kept until it expires', () => {
  it('a reload keeps the user signed in', () => {
    startSignIn()
    google.issue(idToken('owner@example.com', Date.now() + HOUR))

    renderAt('/purchases/7', startSignIn())

    expect(screen.getByText('Purchase screen')).toBeInTheDocument()
  })
})

describe('Leaving sign-in drops the ledger data held', () => {
  /** Signed in, on the home screen, with a month of purchases already loaded into the cache. */
  function signedInWithLoadedLedger() {
    const signIn = startSignIn()
    act(() => google.issue(idToken('owner@example.com', Date.now() + HOUR)))

    const client = new QueryClient()
    client.setQueryData(['purchases', '2026-12-01', '2027-01-01'], [{ id: 1 }])
    renderAt('/', signIn, client)

    return { signIn, client }
  }

  it('keeps what was loaded while signed in', () => {
    const { client } = signedInWithLoadedLedger()

    expect(client.getQueryCache().getAll()).toHaveLength(1)
  })

  it('signing out drops what was loaded', () => {
    const { signIn, client } = signedInWithLoadedLedger()

    act(() => signIn.signOut())

    expect(client.getQueryCache().getAll()).toHaveLength(0)
  })

  it('a refused account drops what was loaded', () => {
    const { signIn, client } = signedInWithLoadedLedger()

    act(() => signIn.forbidden())

    expect(client.getQueryCache().getAll()).toHaveLength(0)
  })

  it('a session that ends after a failed renewal drops what was loaded', () => {
    const { signIn, client } = signedInWithLoadedLedger()

    act(() => signIn.expired())

    expect(client.getQueryCache().getAll()).toHaveLength(0)
  })
})

describe('Sign-in is shared between open tabs', () => {
  it('signing in in one tab signs in the others', () => {
    const events = new EventTarget()
    const signIn = new SignIn('client.apps.googleusercontent.com', google, Date.now, events)
    setSignInSession(signIn)
    renderAt('/purchases/7', signIn)
    expect(screen.getByRole('heading', { name: /sign in/i })).toBeInTheDocument()

    const expiresAt = Date.now() + HOUR
    const newValue = JSON.stringify({
      token: idToken('owner@example.com', expiresAt),
      expiresAt,
      email: 'owner@example.com',
    })
    localStorage.setItem(HELD_TOKEN_KEY, newValue)
    act(() => {
      events.dispatchEvent(new StorageEvent('storage', { key: HELD_TOKEN_KEY, newValue }))
    })

    expect(screen.getByText('Purchase screen')).toBeInTheDocument()
  })

  it('signing out in one tab signs out the others', () => {
    const events = new EventTarget()
    const signIn = new SignIn('client.apps.googleusercontent.com', google, Date.now, events)
    setSignInSession(signIn)
    act(() => google.issue(idToken('owner@example.com', Date.now() + HOUR)))
    renderAt('/', signIn)
    expect(screen.getByText('Home screen')).toBeInTheDocument()

    localStorage.removeItem(HELD_TOKEN_KEY)
    act(() => {
      events.dispatchEvent(new StorageEvent('storage', { key: HELD_TOKEN_KEY, newValue: null }))
    })

    expect(screen.getByRole('heading', { name: /sign in/i })).toBeInTheDocument()
  })
})
