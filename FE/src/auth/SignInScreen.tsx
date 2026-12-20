import { useId } from 'react'

import { GoogleButton } from './GoogleButton'
import type { SignIn, SignInState } from './signIn'

import styles from './SignInScreen.module.css'

interface Props {
  signIn: SignIn
  state: SignInState
}

/**
 * What the client shows instead of the ledger until it holds a token: nothing from the ledger, and
 * one way forward. An account the ledger refused is named, so the user knows which one to change.
 */
export function SignInScreen({ signIn, state }: Props) {
  const headingId = useId()

  return (
    <main className={styles.page} aria-labelledby={headingId}>
      <div className={styles.panel}>
        <h1 id={headingId} className={styles.title}>
          Sign in
        </h1>

        {state.status === 'forbidden' ? (
          <div role="alert" className={styles.refusal}>
            <p
              className={styles.account}
            >{`${state.email ?? 'This account'} may not use this ledger.`}</p>
            <p>Sign in with a different account.</p>
          </div>
        ) : (
          <p className={styles.lede}>Sign in with Google to use your expense ledger.</p>
        )}

        <GoogleButton signIn={signIn} />
      </div>
    </main>
  )
}
