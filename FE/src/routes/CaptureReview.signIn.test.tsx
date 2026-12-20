import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { setSignInSession } from '../api/session'
import type { CaptureResult } from '../api/types'
import { recordPurchase } from '../api/writes'
import { HELD_TOKEN_KEY } from '../auth/heldToken'
import { SignIn } from '../auth/signIn'
import { SignInGate } from '../auth/SignInGate'
import { confirmationOf } from '../capture/review'
import { FakeGoogle, idToken } from '../test/signInFakes'

import { CaptureReview } from './CaptureReview'

/**
 * Scenarios from browser-client: "An expired token is renewed without losing the screen" and "Sign-in
 * is shared between open tabs", driven
 * through the real review screen and the real ledger call, with only `fetch` and Google faked.
 */

vi.mock('../api/queries', async importActual => ({
  ...(await importActual<typeof import('../api/queries')>()),
  useCategories: () => ({ data: [{ id: 3, code: 'groceries', name: 'Groceries' }] }),
  useUnits: () => ({ data: [{ id: 5, code: 'kg', name: 'Kilogram', symbol: 'kg' }] }),
}))

const HOUR = 3_600_000
const fetchMock = vi.fn()
let google: FakeGoogle

function startSignIn() {
  const signIn = new SignIn('client.apps.googleusercontent.com', google)
  setSignInSession(signIn)
  return signIn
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

const noFiscal = { ikof: null, jikr: null, issuerTaxNumber: null, createdAt: null, total: null }

const capture: CaptureResult = {
  tempKey: '0f2b0a3c-0000-4000-8000-000000000001',
  state: 'Extracted',
  failureReason: null,
  result: {
    engineName: 'vision-gpt',
    engineVersion: '1',
    stepsRun: ['vision'],
    candidates: [
      {
        lineNumber: 1,
        description: 'Bread',
        amount: 2.5,
        quantity: 1,
        unitPrice: 2.5,
        listUnitPrice: null,
        discountAmount: null,
        taxRatePercent: null,
        categoryRaw: null,
        unitRaw: null,
        categoryId: 3,
        unitId: 5,
        provenance: {},
        reportedConfidence: {},
        unitInferred: false,
      },
    ],
    total: 2.5,
    taxRatePercent: null,
    taxAmount: null,
    merchantName: 'Mercadona',
    merchantTaxId: null,
    provenance: {},
    reportedConfidence: {},
  },
  validation: { checks: [] },
  supplied: noFiscal,
  extracted: { ...noFiscal, createdAt: '2026-09-01T10:15:00' },
  fiscalSource: 'DecodedFromCode',
  fiscalPayload: null,
  alreadyRecorded: null,
}

function answer(status: number, body: unknown) {
  return { ok: status < 300, status, json: async () => body }
}

describe('An expired token is renewed without losing the screen', () => {
  it('a review in progress survives a sign-in', async () => {
    const signIn = startSignIn()
    act(() => google.issue(idToken('owner@example.com', Date.now() + HOUR)))
    const saved = vi.fn()
    fetchMock
      .mockResolvedValueOnce(
        answer(401, {
          code: 'auth.unauthenticated',
          message: 'Sign in to use the ledger.',
          fields: {},
        }),
      )
      .mockResolvedValueOnce(answer(201, { purchase: { id: 41 } }))

    render(
      <QueryClientProvider client={new QueryClient()}>
        <SignInGate signIn={signIn}>
          <CaptureReview
            capture={capture}
            onConfirm={edits => void recordPurchase(confirmationOf(capture, edits)).then(saved)}
            failure={null}
            isConfirming={false}
          />
        </SignInGate>
      </QueryClientProvider>,
    )

    const description = within(screen.getAllByTestId('line')[0]).getByLabelText(/description/i)
    await userEvent.clear(description)
    await userEvent.type(description, 'Rye bread')
    await userEvent.click(screen.getByRole('button', { name: /confirm/i }))

    const prompt = await screen.findByRole('dialog', { name: /sign in again/i })
    expect(prompt).toBeInTheDocument()
    expect(within(screen.getAllByTestId('line')[0]).getByLabelText(/description/i)).toHaveValue(
      'Rye bread',
    )

    const renewed = idToken('owner@example.com', Date.now() + 2 * HOUR)
    act(() => google.issue(renewed))

    await waitFor(() => expect(saved).toHaveBeenCalled())
    expect(screen.queryByRole('dialog', { name: /sign in again/i })).not.toBeInTheDocument()
    expect(within(screen.getAllByTestId('line')[0]).getByLabelText(/description/i)).toHaveValue(
      'Rye bread',
    )
    const repeated = fetchMock.mock.calls[1][1] as RequestInit
    expect(new Headers(repeated.headers).get('authorization')).toBe(`Bearer ${renewed}`)
    expect(repeated.body).toEqual(expect.stringContaining('Rye bread'))
  })

  it('turning the prompt away keeps the screen and reports the refusal there', async () => {
    const signIn = startSignIn()
    act(() => google.issue(idToken('owner@example.com', Date.now() + HOUR)))
    fetchMock.mockResolvedValue(
      answer(401, {
        code: 'auth.unauthenticated',
        message: 'Sign in to use the ledger.',
        fields: {},
      }),
    )
    const failed = vi.fn()

    render(
      <QueryClientProvider client={new QueryClient()}>
        <SignInGate signIn={signIn}>
          <CaptureReview
            capture={capture}
            onConfirm={edits => void recordPurchase(confirmationOf(capture, edits)).catch(failed)}
            failure={null}
            isConfirming={false}
          />
        </SignInGate>
      </QueryClientProvider>,
    )

    await userEvent.click(screen.getByRole('button', { name: /confirm/i }))
    await userEvent.click(await screen.findByRole('button', { name: /not now/i }))

    await waitFor(() => expect(failed).toHaveBeenCalled())
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(screen.getAllByTestId('line')).toHaveLength(1)
  })
})

describe('Sign-in is shared between open tabs', () => {
  it('a renewal in one tab answers a prompt in another', async () => {
    const events = new EventTarget()
    const signIn = new SignIn('client.apps.googleusercontent.com', google, Date.now, events)
    setSignInSession(signIn)
    act(() => google.issue(idToken('owner@example.com', Date.now() + HOUR)))
    const saved = vi.fn()
    fetchMock
      .mockResolvedValueOnce(
        answer(401, {
          code: 'auth.unauthenticated',
          message: 'Sign in to use the ledger.',
          fields: {},
        }),
      )
      .mockResolvedValueOnce(answer(201, { purchase: { id: 41 } }))

    render(
      <QueryClientProvider client={new QueryClient()}>
        <SignInGate signIn={signIn}>
          <CaptureReview
            capture={capture}
            onConfirm={edits => void recordPurchase(confirmationOf(capture, edits)).then(saved)}
            failure={null}
            isConfirming={false}
          />
        </SignInGate>
      </QueryClientProvider>,
    )

    const description = within(screen.getAllByTestId('line')[0]).getByLabelText(/description/i)
    await userEvent.clear(description)
    await userEvent.type(description, 'Rye bread')
    await userEvent.click(screen.getByRole('button', { name: /confirm/i }))
    await screen.findByRole('dialog', { name: /sign in again/i })

    // The other tab got a new token: it is stored there, and this tab hears of it.
    const expiresAt = Date.now() + 2 * HOUR
    const renewed = idToken('owner@example.com', expiresAt)
    const newValue = JSON.stringify({ token: renewed, expiresAt, email: 'owner@example.com' })
    localStorage.setItem(HELD_TOKEN_KEY, newValue)
    act(() => {
      events.dispatchEvent(new StorageEvent('storage', { key: HELD_TOKEN_KEY, newValue }))
    })

    await waitFor(() => expect(saved).toHaveBeenCalled())
    expect(screen.queryByRole('dialog', { name: /sign in again/i })).not.toBeInTheDocument()
    expect(within(screen.getAllByTestId('line')[0]).getByLabelText(/description/i)).toHaveValue(
      'Rye bread',
    )
    const repeated = fetchMock.mock.calls[1][1] as RequestInit
    expect(new Headers(repeated.headers).get('authorization')).toBe(`Bearer ${renewed}`)
    expect(repeated.body).toEqual(expect.stringContaining('Rye bread'))
  })
})
