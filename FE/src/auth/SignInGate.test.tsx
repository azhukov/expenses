import { act, render, screen } from '@testing-library/react'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { setSignInSession } from '../api/session'
import { FakeGoogle, idToken } from '../test/signInFakes'

import { SignIn } from './signIn'
import { SignInGate } from './SignInGate'

/**
 * Scenarios from browser-client: "The client asks for sign-in before showing the ledger", "A token
 * is kept until it expires".
 */

const HOUR = 3_600_000
const fetchMock = vi.fn()
let google: FakeGoogle

function startSignIn() {
  const signIn = new SignIn('client.apps.googleusercontent.com', google)
  setSignInSession(signIn)
  return signIn
}

function renderAt(path: string, signIn: SignIn | null) {
  const router = createMemoryRouter(
    [
      { path: '/', element: <p>Home screen</p> },
      { path: '/purchases/:id', element: <p>Purchase screen</p> },
    ],
    { initialEntries: [path] },
  )

  return render(
    <SignInGate signIn={signIn}>
      <RouterProvider router={router} />
    </SignInGate>,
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
