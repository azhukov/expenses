import { useEffect, useRef } from 'react'

import type { SignIn } from './signIn'

import styles from './GoogleButton.module.css'

/**
 * Google's own "Sign in with Google" button. Google draws it, so it is the one place an
 * interactive sign-in can start; whatever it issues reaches the sign-in through its callback.
 */
export function GoogleButton({ signIn }: { signIn: SignIn }) {
  const slot = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (slot.current) {
      signIn.renderButton(slot.current)
    }
  }, [signIn])

  return <div ref={slot} className={styles.slot} />
}
