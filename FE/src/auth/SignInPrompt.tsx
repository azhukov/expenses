import { useEffect, useId, useRef, type KeyboardEvent } from 'react'

import { GoogleButton } from './GoogleButton'
import type { SignIn } from './signIn'

import styles from './SignInPrompt.module.css'

/**
 * Asks for sign-in over whatever screen is open, which stays mounted underneath with everything
 * entered on it (add-google-sign-in D6). Signing in repeats the request that was refused; turning
 * the prompt away lets that request fail as it would have, where the screen reports it.
 */
export function SignInPrompt({ signIn }: { signIn: SignIn }) {
  const headingId = useId()
  const bodyId = useId()
  const dismiss = useRef<HTMLButtonElement>(null)

  useEffect(() => {
    dismiss.current?.focus()
  }, [])

  function closeOnEscape(event: KeyboardEvent<HTMLDivElement>) {
    if (event.key === 'Escape') {
      signIn.stopAsking()
    }
  }

  return (
    <div className={styles.backdrop}>
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby={headingId}
        aria-describedby={bodyId}
        className={styles.dialog}
        onKeyDown={closeOnEscape}
      >
        <h2 id={headingId} className={styles.title}>
          Sign in again
        </h2>
        <p id={bodyId}>
          Your sign-in has expired. Sign in to carry on — nothing on this screen is lost.
        </p>

        <GoogleButton signIn={signIn} />

        <div className={styles.actions}>
          <button
            ref={dismiss}
            type="button"
            className={styles.dismiss}
            onClick={() => signIn.stopAsking()}
          >
            Not now
          </button>
        </div>
      </div>
    </div>
  )
}
