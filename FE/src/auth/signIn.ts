import type { SignInSession } from '../api/session'

import type { GoogleIdentity } from './googleIdentity'
import {
  decodeToken,
  forgetToken,
  holdToken,
  readHeldToken,
  watchHeldToken,
  type HeldToken,
} from './heldToken'

/** Where the client stands with sign-in. Changes only on an event, never because time passed. */
export type SignInStatus = 'signed-out' | 'signed-in' | 'forbidden'

/** What the screens render from. */
export interface SignInState {
  status: SignInStatus
  /** The account signed in, or the one the ledger refused. */
  email: string | null
  /** Whether the in-place prompt is being shown over the current screen. */
  asking: boolean
}

/** How close to expiry a token may be when capture opens before it is renewed (spec: ten minutes). */
export const RENEW_BEFORE_CAPTURE_MS = 10 * 60_000

/**
 * How long a renewal waits for Google before giving up on it. A prompt Google decided to show and
 * the user ignores would otherwise hold a request open indefinitely; giving up hands it to the
 * in-place prompt instead.
 */
const RENEW_TIMEOUT_MS = 10_000

type Waiter = (token: string | null) => void

/**
 * The client's sign-in: holds the token, renews it, asks the user in place, and is the session the
 * ledger calls sign with (add-google-sign-in D5, D6).
 *
 * The status deliberately does not follow the clock. A token that expires while a screen is open is
 * simply no longer sent; the screen stays mounted, and the refusal that follows is what renews it.
 * Flipping to the sign-in screen at the moment of expiry would unmount a review in progress.
 */
export class SignIn implements SignInSession {
  private held: HeldToken | null
  private snapshot: SignInState
  private readonly listeners = new Set<() => void>()
  private renewers: Waiter[] = []
  private askers: Waiter[] = []
  private readonly google: GoogleIdentity
  private readonly now: () => number

  /**
   * @param storageEvents where another tab's changes to the held token are heard: the window, or a
   * test's own target, so that no listener outlives the test that made it.
   */
  constructor(
    clientId: string,
    google: GoogleIdentity,
    now: () => number = Date.now,
    storageEvents: EventTarget = window,
  ) {
    this.google = google
    this.now = now
    this.held = readHeldToken(now())
    this.snapshot = {
      status: this.held ? 'signed-in' : 'signed-out',
      email: this.held?.email ?? null,
      asking: false,
    }

    google.initialize(clientId, token => this.accept(token))
    watchHeldToken(held => this.fromOtherTab(held), now, storageEvents)
  }

  /** The current state, the same object until it changes, as `useSyncExternalStore` needs. */
  state(): SignInState {
    return this.snapshot
  }

  subscribe(listener: () => void): () => void {
    this.listeners.add(listener)
    return () => this.listeners.delete(listener)
  }

  token(): string | null {
    return this.held && this.held.expiresAt > this.now() ? this.held.token : null
  }

  renew(): Promise<string | null> {
    return new Promise(resolve => {
      let settled = false

      const settle: Waiter = token => {
        if (settled) {
          return
        }

        settled = true
        clearTimeout(timer)
        this.renewers = this.renewers.filter(waiter => waiter !== settle)
        resolve(token)
      }

      const timer = setTimeout(() => {
        this.google.cancel()
        settle(null)
      }, RENEW_TIMEOUT_MS)

      this.renewers.push(settle)
      this.google.prompt(() => settle(null))
    })
  }

  /**
   * Starts a silent renewal when the held token has less than ten minutes left, and does not wait
   * for it: capture must not be held up, and a renewal that needs the user is left to the first
   * refused request (spec: "A renewal that needs the user does not stand before the camera").
   */
  renewIfExpiring(): void {
    if (this.held && this.held.expiresAt - this.now() < RENEW_BEFORE_CAPTURE_MS) {
      void this.renew()
    }
  }

  askUser(): Promise<string | null> {
    return new Promise(resolve => {
      this.askers.push(resolve)
      this.update({ ...this.snapshot, asking: true })
    })
  }

  /** The user turned the in-place prompt away: whatever waited on it fails as it would have. */
  stopAsking(): void {
    this.releaseAskers(null)
    this.update({ ...this.snapshot, asking: false })
  }

  /** Draws Google's button, through which every interactive sign-in arrives. */
  renderButton(parent: HTMLElement): void {
    this.google.renderButton(parent)
  }

  signOut(): void {
    this.forget()
    this.google.disableAutoSelect()
    this.releaseAskers(null)
    this.update({ status: 'signed-out', email: null, asking: false })
  }

  expired(): void {
    this.forget()
    this.releaseAskers(null)
    this.update({ status: 'signed-out', email: null, asking: false })
  }

  /**
   * The account is named on the sign-in screen, and automatic selection is stopped, or Google would
   * hand the same refused account straight back.
   */
  forbidden(): void {
    const email = this.held?.email ?? this.snapshot.email
    this.forget()
    this.google.disableAutoSelect()
    this.releaseAskers(null)
    this.update({ status: 'forbidden', email, asking: false })
  }

  private accept(token: string) {
    const held = decodeToken(token)

    if (!held) {
      return
    }

    holdToken(held)
    this.adopt(held)
  }

  /**
   * Another tab signed in, renewed, or signed out (polish-sign-out D4). A token it obtained is
   * used here as if Google had issued it here, answering any renewal or prompt waiting on one, but
   * is not written back: it is already stored. A removal signs this tab out; automatic selection
   * was already stopped by the tab that signed out, and Google keeps that for the browser.
   */
  private fromOtherTab(held: HeldToken | null) {
    if (held) {
      this.adopt(held)
    } else if (this.snapshot.status === 'signed-in') {
      this.held = null
      this.releaseAskers(null)
      this.update({ status: 'signed-out', email: null, asking: false })
    }
  }

  private adopt(held: HeldToken) {
    this.held = held
    this.update({ status: 'signed-in', email: held.email, asking: false })

    const renewers = this.renewers
    this.renewers = []
    renewers.forEach(waiter => waiter(held.token))
    this.releaseAskers(held.token)
  }

  private releaseAskers(token: string | null) {
    const askers = this.askers
    this.askers = []
    askers.forEach(waiter => waiter(token))
  }

  private forget() {
    this.held = null
    forgetToken()
  }

  private update(next: SignInState) {
    this.snapshot = next
    this.listeners.forEach(listener => listener())
  }
}
