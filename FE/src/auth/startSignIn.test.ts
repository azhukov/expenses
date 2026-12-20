import { afterEach, describe, expect, it } from 'vitest'

import { setSignInSession, signInSession } from '../api/session'
import { FakeGoogle } from '../test/signInFakes'

import { startSignIn } from './startSignIn'

afterEach(() => setSignInSession(null))

describe('Starting sign-in from the served configuration', () => {
  it('signs in no-one when no client ID was served', () => {
    const signIn = startSignIn({ apiUrl: 'http://ledger.test:9000' }, () => new FakeGoogle())

    expect(signIn).toBeNull()
    expect(signInSession()).toBeNull()
  })

  it('starts a sign-in for the served client ID and hands it to the ledger calls', () => {
    const google = new FakeGoogle()

    const signIn = startSignIn(
      { apiUrl: 'http://ledger.test:9000', googleClientId: 'client.apps.googleusercontent.com' },
      () => google,
    )

    expect(signIn).not.toBeNull()
    expect(signInSession()).toBe(signIn)
    expect(google.clientId).toBe('client.apps.googleusercontent.com')
  })
})
