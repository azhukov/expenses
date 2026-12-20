import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { FakeGoogle, idToken } from '../test/signInFakes'

import { HELD_TOKEN_KEY } from './heldToken'
import { SignIn } from './signIn'

const NOW = Date.UTC(2026, 11, 20, 12, 0, 0)
const MINUTE = 60_000

let google: FakeGoogle
let now: number

function signIn() {
  return new SignIn('client.apps.googleusercontent.com', google, () => now)
}

beforeEach(() => {
  google = new FakeGoogle()
  now = NOW
  localStorage.clear()
})

afterEach(() => {
  localStorage.clear()
})

describe('Signing in', () => {
  it('starts signed out with nothing held', () => {
    const session = signIn()

    expect(session.state()).toEqual({ status: 'signed-out', email: null, asking: false })
    expect(session.token()).toBeNull()
    expect(google.clientId).toBe('client.apps.googleusercontent.com')
  })

  it('holds the token Google issues, with its expiry and address', () => {
    const session = signIn()
    const token = idToken('owner@example.com', NOW + 60 * MINUTE)

    google.issue(token)

    expect(session.state()).toEqual({
      status: 'signed-in',
      email: 'owner@example.com',
      asking: false,
    })
    expect(session.token()).toBe(token)
    expect(JSON.parse(localStorage.getItem(HELD_TOKEN_KEY)!)).toEqual({
      token,
      expiresAt: NOW + 60 * MINUTE,
      email: 'owner@example.com',
    })
  })

  it('tells subscribers when the state changes', () => {
    const session = signIn()
    let calls = 0
    session.subscribe(() => (calls += 1))

    google.issue(idToken('owner@example.com', NOW + 60 * MINUTE))

    expect(calls).toBeGreaterThan(0)
  })
})

describe('A token is kept until it expires', () => {
  it('a reload keeps the user signed in', () => {
    const token = idToken('owner@example.com', NOW + 30 * MINUTE)
    signIn()
    google.issue(token)

    const reloaded = signIn()

    expect(reloaded.state().status).toBe('signed-in')
    expect(reloaded.token()).toBe(token)
  })

  it('an expired token is not sent', () => {
    localStorage.setItem(
      HELD_TOKEN_KEY,
      JSON.stringify({ token: 'old', expiresAt: NOW - MINUTE, email: 'owner@example.com' }),
    )

    const session = signIn()

    expect(session.token()).toBeNull()
    expect(session.state().status).toBe('signed-out')
  })

  it('a token that expires while the client is open is not sent, and the screen stays signed in', () => {
    const session = signIn()
    google.issue(idToken('owner@example.com', NOW + 5 * MINUTE))

    now = NOW + 6 * MINUTE

    expect(session.token()).toBeNull()
    expect(session.state().status).toBe('signed-in')
  })
})

describe('Renewing', () => {
  it('resolves with the token Google issues without the user', async () => {
    const session = signIn()
    google.issue(idToken('owner@example.com', NOW + MINUTE))
    const renewed = idToken('owner@example.com', NOW + 60 * MINUTE)
    google.nextCredential = renewed

    await expect(session.renew()).resolves.toBe(renewed)
    expect(session.token()).toBe(renewed)
  })

  it('reports that the user is needed when Google skips the prompt', async () => {
    const session = signIn()

    await expect(session.renew()).resolves.toBeNull()
  })
})

describe('Asking the user in place', () => {
  it('shows the prompt and resolves with the token the user signs in with', async () => {
    const session = signIn()
    google.issue(idToken('owner@example.com', NOW - MINUTE))
    const asked = session.askUser()

    expect(session.state().asking).toBe(true)
    const token = idToken('owner@example.com', NOW + 60 * MINUTE)
    google.issue(token)

    await expect(asked).resolves.toBe(token)
    expect(session.state().asking).toBe(false)
    expect(session.state().status).toBe('signed-in')
  })

  it('resolves with nothing when the user turns the prompt away', async () => {
    const session = signIn()
    const asked = session.askUser()

    session.stopAsking()

    await expect(asked).resolves.toBeNull()
    expect(session.state().asking).toBe(false)
  })
})

describe('Capture starts with a token that will last', () => {
  it('renews a token with less than ten minutes left', () => {
    const session = signIn()
    google.issue(idToken('owner@example.com', NOW + 5 * MINUTE))

    session.renewIfExpiring()

    expect(google.prompts).toBe(1)
  })

  it('does not renew a fresh token', () => {
    const session = signIn()
    google.issue(idToken('owner@example.com', NOW + 40 * MINUTE))

    session.renewIfExpiring()

    expect(google.prompts).toBe(0)
  })
})

describe('Signing out', () => {
  it('forgets the token, stops automatic selection and shows sign-in', () => {
    const session = signIn()
    google.issue(idToken('owner@example.com', NOW + 60 * MINUTE))

    session.signOut()

    expect(session.state()).toEqual({ status: 'signed-out', email: null, asking: false })
    expect(localStorage.getItem(HELD_TOKEN_KEY)).toBeNull()
    expect(google.autoSelectDisabled).toBe(1)
    expect(signIn().state().status).toBe('signed-out')
  })
})

describe('Refusals', () => {
  it('a refused account is forgotten and named', () => {
    const session = signIn()
    google.issue(idToken('someone@example.com', NOW + 60 * MINUTE))

    session.forbidden()

    expect(session.state()).toEqual({
      status: 'forbidden',
      email: 'someone@example.com',
      asking: false,
    })
    expect(session.token()).toBeNull()
    expect(localStorage.getItem(HELD_TOKEN_KEY)).toBeNull()
    expect(google.autoSelectDisabled).toBe(1)
  })

  it('a session refused again after renewal returns to sign-in', () => {
    const session = signIn()
    google.issue(idToken('owner@example.com', NOW + 60 * MINUTE))

    session.expired()

    expect(session.state().status).toBe('signed-out')
    expect(localStorage.getItem(HELD_TOKEN_KEY)).toBeNull()
  })
})

describe('Sign-in is shared between open tabs', () => {
  /** Another tab of the client, as this one sees it: the stored value changes, then the event arrives. */
  function fromOtherTab(
    events: EventTarget,
    held: object | null,
    key: string | null = HELD_TOKEN_KEY,
  ) {
    const newValue = held === null ? null : JSON.stringify(held)

    if (newValue === null) {
      localStorage.removeItem(HELD_TOKEN_KEY)
    } else {
      localStorage.setItem(HELD_TOKEN_KEY, newValue)
    }

    events.dispatchEvent(new StorageEvent('storage', { key, newValue }))
  }

  function heldFor(email: string, expiresAt: number) {
    return { token: idToken(email, expiresAt), expiresAt, email }
  }

  function tab(events: EventTarget) {
    return new SignIn('client.apps.googleusercontent.com', google, () => now, events)
  }

  it('signing out in one tab signs out the others', () => {
    const events = new EventTarget()
    const session = tab(events)
    google.issue(idToken('owner@example.com', NOW + 60 * MINUTE))
    const disabledBefore = google.autoSelectDisabled

    fromOtherTab(events, null)

    expect(session.state()).toEqual({ status: 'signed-out', email: null, asking: false })
    expect(session.token()).toBeNull()
    expect(google.autoSelectDisabled).toBe(disabledBefore)
  })

  it('storage cleared in another tab counts as signing out', () => {
    const events = new EventTarget()
    const session = tab(events)
    google.issue(idToken('owner@example.com', NOW + 60 * MINUTE))

    localStorage.clear()
    events.dispatchEvent(new StorageEvent('storage', { key: null, newValue: null }))

    expect(session.state().status).toBe('signed-out')
  })

  it('signing in in one tab signs in the others', () => {
    const events = new EventTarget()
    const session = tab(events)
    const held = heldFor('owner@example.com', NOW + 60 * MINUTE)

    fromOtherTab(events, held)

    expect(session.state()).toEqual({
      status: 'signed-in',
      email: 'owner@example.com',
      asking: false,
    })
    expect(session.token()).toBe(held.token)
  })

  it('a renewal in one tab answers a prompt in another', async () => {
    const events = new EventTarget()
    const session = tab(events)
    google.issue(idToken('owner@example.com', NOW + 5 * MINUTE))
    // Google neither issues nor skips: the renewal waits, as one shown and not yet answered would.
    google.prompt = () => {}
    const renewing = session.renew()
    const asking = session.askUser()
    expect(session.state().asking).toBe(true)

    const held = heldFor('owner@example.com', NOW + 60 * MINUTE)
    fromOtherTab(events, held)

    await expect(asking).resolves.toBe(held.token)
    await expect(renewing).resolves.toBe(held.token)
    expect(session.state().asking).toBe(false)
  })

  it('ignores a token from another tab that has already expired', () => {
    const events = new EventTarget()
    const session = tab(events)

    fromOtherTab(events, heldFor('owner@example.com', NOW - MINUTE))

    expect(session.state().status).toBe('signed-out')
    expect(session.token()).toBeNull()
  })

  it('ignores changes to other keys', () => {
    const events = new EventTarget()
    const session = tab(events)
    google.issue(idToken('owner@example.com', NOW + 60 * MINUTE))

    events.dispatchEvent(new StorageEvent('storage', { key: 'something.else', newValue: null }))

    expect(session.state().status).toBe('signed-in')
  })

  it('does not write back a token another tab wrote', () => {
    const events = new EventTarget()
    tab(events)
    const setItem = vi.spyOn(Storage.prototype, 'setItem')

    try {
      const held = heldFor('owner@example.com', NOW + 60 * MINUTE)
      localStorage.setItem(HELD_TOKEN_KEY, JSON.stringify(held))
      setItem.mockClear()
      events.dispatchEvent(
        new StorageEvent('storage', { key: HELD_TOKEN_KEY, newValue: JSON.stringify(held) }),
      )

      expect(setItem).not.toHaveBeenCalled()
    } finally {
      setItem.mockRestore()
    }
  })
})
