import { useCallback, useContext, useSyncExternalStore } from 'react'

import type { SignIn, SignInState } from './signIn'
import { SignInContext } from './signInContext'

/** The client's sign-in and its current state, both null where nobody signs in. */
export function useSignIn(): { signIn: SignIn | null; state: SignInState | null } {
  const signIn = useContext(SignInContext)

  const subscribe = useCallback(
    (listener: () => void) => (signIn ? signIn.subscribe(listener) : () => {}),
    [signIn],
  )
  const snapshot = useCallback(() => (signIn ? signIn.state() : null), [signIn])

  return { signIn, state: useSyncExternalStore(subscribe, snapshot) }
}
