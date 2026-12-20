/**
 * What the ledger calls need from sign-in, and nothing more. The calls live in `api/`, which knows
 * nothing about the app above it, so sign-in is handed to them rather than imported: `auth/`
 * registers itself here when a client ID is configured (add-google-sign-in D5, D6).
 */
export interface SignInSession {
  /** The held token, or null where there is none or it has expired: an expired token is not sent. */
  token(): string | null

  /** A new token obtained without asking the user, or null where Google needs the user to act. */
  renew(): Promise<string | null>

  /**
   * Asks the user to sign in over the current screen, keeping it mounted. Resolves with the new
   * token, or null when the user turns the prompt away.
   */
  askUser(): Promise<string | null>

  /** A request was refused again after renewal: the session is over and sign-in is shown. */
  expired(): void

  /** The ledger refused the signed-in account itself: it may not use the ledger. */
  forbidden(): void
}

let current: SignInSession | null = null

/** Hands the ledger calls the session to sign their requests with; null where there is no sign-in. */
export function setSignInSession(session: SignInSession | null): void {
  current = session
}

/** The session ledger calls sign their requests with, or null where the client signs in no-one. */
export function signInSession(): SignInSession | null {
  return current
}
