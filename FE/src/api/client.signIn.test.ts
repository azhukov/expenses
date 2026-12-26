import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { LedgerError, read, readBlob, send } from './client'
import { setSignInSession, type SignInSession } from './session'
import { captureReceipt, deletePurchase } from './writes'

/**
 * Scenarios from browser-client: "Every ledger request carries the token", "An expired token is
 * renewed without losing the screen", "The sign-in client ID is configured when the client is
 * served" (the ledger-side half) and the 403 handling of "The client asks for sign-in before showing
 * the ledger".
 */

const fetchMock = vi.fn()

class FakeSession implements SignInSession {
  held: string | null = 'first'
  renewals: (string | null)[] = []
  askings: (string | null)[] = []
  expiredCalls = 0
  forbiddenCalls = 0

  token() {
    return this.held
  }

  renew() {
    const token = this.renewals.shift() ?? null
    this.held = token ?? this.held
    return Promise.resolve(token)
  }

  askUser() {
    const token = this.askings.shift() ?? null
    this.held = token ?? this.held
    return Promise.resolve(token)
  }

  expired() {
    this.expiredCalls += 1
  }

  forbidden() {
    this.forbiddenCalls += 1
  }
}

function answer(status: number, body: unknown = {}) {
  const response = {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
    blob: async () => new Blob(),
    clone: () => response,
  }

  return response
}

const unauthenticated = answer(401, {
  code: 'auth.unauthenticated',
  message: 'Sign in to use the ledger.',
  fields: {},
})

function authorization(call: number) {
  return new Headers((fetchMock.mock.calls[call][1] as RequestInit).headers).get('authorization')
}

let session: FakeSession

beforeEach(() => {
  vi.stubGlobal('fetch', fetchMock)
  session = new FakeSession()
  setSignInSession(session)
})

afterEach(() => {
  fetchMock.mockReset()
  vi.unstubAllGlobals()
  setSignInSession(null)
})

describe('Every ledger request carries the token', () => {
  it('a read carries the token', async () => {
    fetchMock.mockResolvedValue(answer(200, []))

    await read('/purchases')

    expect(authorization(0)).toBe('Bearer first')
  })

  it('a write, a file read and a delete carry the token', async () => {
    fetchMock.mockResolvedValue(answer(200, {}))

    await send('/purchases', {})
    await readBlob('/purchases/export', 'text/csv')
    await deletePurchase(7)

    expect([authorization(0), authorization(1), authorization(2)]).toEqual([
      'Bearer first',
      'Bearer first',
      'Bearer first',
    ])
  })

  it('an upload carries the token', async () => {
    fetchMock.mockResolvedValue(answer(200, {}))

    await captureReceipt(new File(['x'], 'receipt.jpg', { type: 'image/jpeg' }))

    expect(authorization(0)).toBe('Bearer first')
  })

  it('keeps the headers each call already sends', async () => {
    fetchMock.mockResolvedValue(answer(200, []))

    await read('/purchases')

    expect(new Headers((fetchMock.mock.calls[0][1] as RequestInit).headers).get('accept')).toBe(
      'application/json',
    )
  })
})

describe('No client ID means no sign-in', () => {
  it('sends no Authorization header without a session', async () => {
    setSignInSession(null)
    fetchMock.mockResolvedValue(answer(200, []))

    await read('/purchases')

    expect(authorization(0)).toBeNull()
  })

  it('a ledger that requires sign-in names the missing setting', async () => {
    setSignInSession(null)
    fetchMock.mockResolvedValue(unauthenticated)

    const failure = await read('/purchases').catch((error: unknown) => error)

    expect(failure).toBeInstanceOf(LedgerError)
    expect((failure as LedgerError).message).toBe('Sign-in is not configured for this client.')
    expect((failure as LedgerError).status).toBe(401)
  })
})

describe('An expired token is renewed without losing the screen', () => {
  it('a silent renewal repeats the request', async () => {
    session.renewals = ['second']
    fetchMock.mockResolvedValueOnce(unauthenticated).mockResolvedValueOnce(answer(200, [{ id: 1 }]))

    await expect(read('/purchases')).resolves.toEqual([{ id: 1 }])
    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(authorization(1)).toBe('Bearer second')
  })

  it('asks the user in place when renewal needs them, then repeats with the same body', async () => {
    session.askings = ['third']
    fetchMock.mockResolvedValueOnce(unauthenticated).mockResolvedValueOnce(answer(200, { id: 9 }))

    await expect(send('/purchases', { amount: 4.2 })).resolves.toEqual({ id: 9 })
    expect(authorization(1)).toBe('Bearer third')
    expect((fetchMock.mock.calls[1][1] as RequestInit).body).toBe(JSON.stringify({ amount: 4.2 }))
  })

  it('repeats an upload with the same form', async () => {
    session.renewals = ['second']
    fetchMock.mockResolvedValueOnce(unauthenticated).mockResolvedValueOnce(answer(200, {}))

    await captureReceipt(new File(['x'], 'receipt.jpg', { type: 'image/jpeg' }))

    const [first, second] = fetchMock.mock.calls.map(call => (call[1] as RequestInit).body)
    expect(second).toBe(first)
  })

  it('a request is repeated at most once', async () => {
    session.renewals = ['second']
    fetchMock.mockResolvedValue(unauthenticated)

    const failure = await read('/purchases').catch((error: unknown) => error)

    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(session.expiredCalls).toBe(1)
    expect((failure as LedgerError).status).toBe(401)
  })

  it('fails as refused when the user turns the prompt away', async () => {
    fetchMock.mockResolvedValue(unauthenticated)

    const failure = await read('/purchases').catch((error: unknown) => error)

    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect((failure as LedgerError).code).toBe('auth.unauthenticated')
    expect(session.expiredCalls).toBe(0)
  })
})

describe('An account that is not allowed', () => {
  it('is reported to sign-in and not retried', async () => {
    fetchMock.mockResolvedValue(
      answer(403, {
        code: 'auth.forbidden',
        message: 'This Google account may not use the ledger.',
        fields: {},
      }),
    )

    const failure = await read('/purchases').catch((error: unknown) => error)

    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(session.forbiddenCalls).toBe(1)
    expect((failure as LedgerError).code).toBe('auth.forbidden')
  })
})

/** A real response, whose body can be read only once, unlike the plain objects `answer` makes. */
function refusal(body: string) {
  return new Response(body, { status: 403 })
}

describe('Losing administrator does not end sign-in', () => {
  it('a refusal to manage users is thrown to the caller and not reported to sign-in', async () => {
    fetchMock.mockResolvedValue(
      refusal(
        JSON.stringify({
          code: 'auth.not_administrator',
          message: 'Only an administrator may manage users.',
          fields: {},
        }),
      ),
    )

    const failure = (await read('/users').catch((error: unknown) => error)) as LedgerError

    expect(session.forbiddenCalls).toBe(0)
    expect(failure.code).toBe('auth.not_administrator')
    expect(failure.message).toBe('Only an administrator may manage users.')
  })

  /** browser-client, "A refused change keeps the user signed in" (add-families D4). */
  it("a refusal to change a family member's purchase is not reported to sign-in either", async () => {
    fetchMock.mockResolvedValue(
      refusal(
        JSON.stringify({
          code: 'purchase.not_owner',
          message: 'Purchase 42 was recorded by ana@example.com, and only they may change it.',
          fields: { id: 42, recordedBy: 'ana@example.com' },
        }),
      ),
    )

    const failure = (await read('/purchases/42').catch((error: unknown) => error)) as LedgerError

    expect(session.forbiddenCalls).toBe(0)
    expect(failure.code).toBe('purchase.not_owner')
  })

  // Guards, true before this rule existed: only those codes are exempt (add-users-screen D3).
  it.each([
    ['an unknown code', JSON.stringify({ code: 'proxy.denied', message: 'No.', fields: {} })],
    ['no JSON body', '<html>Forbidden</html>'],
  ])('a 403 with %s still ends sign-in', async (_, body) => {
    fetchMock.mockResolvedValue(refusal(body))

    await expect(read('/users')).rejects.toBeInstanceOf(LedgerError)

    expect(session.forbiddenCalls).toBe(1)
  })
})
