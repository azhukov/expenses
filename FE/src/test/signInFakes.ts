import type { GoogleIdentity } from '../auth/googleIdentity'

/**
 * A Google ID token as far as the client reads one: a header, a payload with `email` and `exp`, and
 * a signature nobody here checks. The ledger verifies tokens; the client only reads them.
 */
export function idToken(email: string, expiresAt: number): string {
  const encode = (value: object) =>
    btoa(JSON.stringify(value)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')

  return [
    encode({ alg: 'RS256', typ: 'JWT' }),
    encode({ email, email_verified: true, exp: Math.floor(expiresAt / 1000) }),
    'signature',
  ].join('.')
}

/**
 * Google Identity Services, played by the test. `prompt` issues `nextCredential` when one is set,
 * as automatic selection would, and otherwise reports the prompt skipped.
 */
export class FakeGoogle implements GoogleIdentity {
  clientId: string | null = null
  nextCredential: string | null = null
  prompts = 0
  cancels = 0
  autoSelectDisabled = 0
  buttons: HTMLElement[] = []
  private onCredential: ((token: string) => void) | null = null

  initialize(clientId: string, onCredential: (token: string) => void) {
    this.clientId = clientId
    this.onCredential = onCredential
  }

  prompt(onSkipped: () => void) {
    this.prompts += 1

    if (this.nextCredential) {
      this.issue(this.nextCredential)
    } else {
      onSkipped()
    }
  }

  cancel() {
    this.cancels += 1
  }

  renderButton(parent: HTMLElement) {
    this.buttons.push(parent)
  }

  disableAutoSelect() {
    this.autoSelectDisabled += 1
  }

  /** The user finished signing in through a button or One Tap. */
  issue(token: string) {
    this.onCredential?.(token)
  }
}
