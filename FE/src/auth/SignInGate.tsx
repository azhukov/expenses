import { useQueryClient } from '@tanstack/react-query'
import { useEffect, type ReactNode } from 'react'

import type { SignIn } from './signIn'
import { SignInContext } from './signInContext'
import { SignInPrompt } from './SignInPrompt'
import { SignInScreen } from './SignInScreen'
import { useSignIn } from './useSignIn'

interface Props {
  /** Null where no client ID was served: the ledger is shown as it is, with no sign-in step. */
  signIn: SignIn | null
  children: ReactNode
}

/**
 * Stands above the router (add-google-sign-in D7). Until a token is held it shows the sign-in
 * screen in place of the app, so the requested URL is kept and shown once signed in. While signed
 * in, the app stays mounted, and the in-place prompt is drawn over it rather than instead of it.
 */
export function SignInGate({ signIn, children }: Props) {
  return (
    <SignInContext.Provider value={signIn}>
      <Gate>{children}</Gate>
    </SignInContext.Provider>
  )
}

function Gate({ children }: { children: ReactNode }) {
  const { signIn, state } = useSignIn()
  const queryClient = useQueryClient()
  const status = state?.status ?? null

  // Every way out of signed-in — signing out, a session ending, a refused account, another tab —
  // lands here, so the ledger data loaded under that sign-in is dropped in one place. The routes
  // are already unmounted by then, so no screen is observing it (polish-sign-out D3).
  useEffect(() => {
    if (status !== null && status !== 'signed-in') {
      queryClient.clear()
    }
  }, [status, queryClient])

  if (!signIn || !state) {
    return <>{children}</>
  }

  if (state.status !== 'signed-in') {
    return <SignInScreen signIn={signIn} state={state} />
  }

  return (
    <>
      {children}
      {state.asking ? <SignInPrompt signIn={signIn} /> : null}
    </>
  )
}
