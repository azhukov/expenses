/**
 * The part of Google Identity Services this client uses, behind an interface so that tests can put
 * a fake in its place (add-google-sign-in D5). Only this file touches `window.google`.
 */
export interface GoogleIdentity {
  /** Configures the client once. Every credential Google issues afterwards reaches `onCredential`. */
  initialize(clientId: string, onCredential: (token: string) => void): void

  /**
   * Asks Google for a credential, silently where it can (automatic selection). `onSkipped` is called
   * when Google will not issue one without the user acting.
   */
  prompt(onSkipped: () => void): void

  /** Closes a prompt that is still open. */
  cancel(): void

  /** Draws the "Sign in with Google" button into `parent`. */
  renderButton(parent: HTMLElement): void

  /** Stops Google selecting the account automatically next time. */
  disableAutoSelect(): void
}

/** Where Google serves the Identity Services library from. */
export const GOOGLE_IDENTITY_SCRIPT = 'https://accounts.google.com/gsi/client'

/** The slice of `google.accounts.id` this adapter calls. */
interface GoogleAccountsId {
  initialize(options: {
    client_id: string
    callback: (response: { credential: string }) => void
    auto_select: boolean
    use_fedcm_for_prompt: boolean
    cancel_on_tap_outside: boolean
  }): void
  prompt(listener?: (notification: PromptNotification) => void): void
  cancel(): void
  renderButton(parent: HTMLElement, options: Record<string, string>): void
  disableAutoSelect(): void
}

/**
 * What Google reports about a prompt. Under FedCM some of these are no longer called, so each is
 * optional and an absent one counts as "no".
 */
interface PromptNotification {
  isNotDisplayed?: () => boolean
  isSkippedMoment?: () => boolean
  isDismissedMoment?: () => boolean
}

declare global {
  interface Window {
    google?: { accounts: { id: GoogleAccountsId } }
  }
}

/**
 * Loads Google Identity Services and adapts it. The script is added once; a second call while it
 * is on the page reuses it. Rejects when the library cannot be fetched — a blocker, or no network —
 * which the sign-in screen reports rather than showing a button that does nothing.
 */
export function loadGoogleIdentity(): Promise<GoogleIdentity> {
  if (window.google?.accounts.id) {
    return Promise.resolve(adapt(window.google.accounts.id))
  }

  return new Promise((resolve, reject) => {
    let script = document.querySelector<HTMLScriptElement>(
      `script[src="${GOOGLE_IDENTITY_SCRIPT}"]`,
    )

    if (!script) {
      script = document.createElement('script')
      script.src = GOOGLE_IDENTITY_SCRIPT
      script.async = true
      document.head.append(script)
    }

    script.addEventListener('load', () => {
      const id = window.google?.accounts.id

      if (id) {
        resolve(adapt(id))
      } else {
        reject(new Error('Google sign-in loaded without its library.'))
      }
    })
    script.addEventListener('error', () => reject(new Error('Google sign-in could not be loaded.')))
  })
}

function adapt(id: GoogleAccountsId): GoogleIdentity {
  return {
    initialize(clientId, onCredential) {
      id.initialize({
        client_id: clientId,
        callback: response => onCredential(response.credential),
        // Automatic selection is what lets a returning user renew without a tap.
        auto_select: true,
        use_fedcm_for_prompt: true,
        cancel_on_tap_outside: false,
      })
    },
    prompt(onSkipped) {
      id.prompt(notification => {
        if (
          notification.isNotDisplayed?.() ||
          notification.isSkippedMoment?.() ||
          notification.isDismissedMoment?.()
        ) {
          onSkipped()
        }
      })
    },
    cancel() {
      id.cancel()
    },
    renderButton(parent) {
      id.renderButton(parent, {
        type: 'standard',
        theme: 'outline',
        size: 'large',
        text: 'signin_with',
      })
    },
    disableAutoSelect() {
      id.disableAutoSelect()
    },
  }
}

/**
 * Google Identity Services before its library has arrived. The client starts with whatever token it
 * already holds, without waiting for Google; calls made meanwhile are made, in order, once the
 * library is there. Where it never arrives, a prompt counts as skipped, so a refused request falls
 * back to the in-place prompt instead of waiting forever, and nothing else happens.
 */
export function deferredGoogleIdentity(loading: Promise<GoogleIdentity>): GoogleIdentity {
  const ready = loading.then(
    google => google,
    () => null,
  )

  const later = (call: (google: GoogleIdentity) => void, otherwise?: () => void) => {
    void ready.then(google => (google ? call(google) : otherwise?.()))
  }

  return {
    initialize: (clientId, onCredential) =>
      later(google => google.initialize(clientId, onCredential)),
    prompt: onSkipped => later(google => google.prompt(onSkipped), onSkipped),
    cancel: () => later(google => google.cancel()),
    renderButton: parent => later(google => google.renderButton(parent)),
    disableAutoSelect: () => later(google => google.disableAutoSelect()),
  }
}
