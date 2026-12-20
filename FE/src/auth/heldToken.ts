/** A token as the client holds it: the credential, when it stops being accepted, and whose it is. */
export interface HeldToken {
  token: string
  /** Milliseconds since the epoch, from the token's own `exp`. */
  expiresAt: number
  email: string
}

/**
 * The `localStorage` key the held token is kept under, so a reload or a new tab finds it. Not
 * `sessionStorage`, which a new tab or a reopened home-screen app does not share (D5).
 */
export const HELD_TOKEN_KEY = 'expenses.signIn'

/**
 * Reads what the client needs from a Google ID token: its expiry and address. The token is not
 * verified here and nothing here trusts it — the ledger verifies every token it is sent. Null where
 * the token cannot be read at all.
 */
export function decodeToken(token: string): HeldToken | null {
  const payload = token.split('.')[1]

  if (!payload) {
    return null
  }

  try {
    const base64 = payload.replace(/-/g, '+').replace(/_/g, '/')
    const json = new TextDecoder().decode(
      Uint8Array.from(atob(base64), character => character.charCodeAt(0)),
    )
    const claims = JSON.parse(json) as { email?: unknown; exp?: unknown }

    if (typeof claims.email !== 'string' || typeof claims.exp !== 'number') {
      return null
    }

    return { token, expiresAt: claims.exp * 1000, email: claims.email }
  } catch {
    return null
  }
}

/** The held token, or null where none is held, it cannot be read, or it has expired. */
export function readHeldToken(now: number): HeldToken | null {
  return parseHeldToken(storage()?.getItem(HELD_TOKEN_KEY) ?? null, now)
}

/**
 * Calls back whenever another tab changes the held token: with the token it now holds, or with
 * null where it was removed, cleared with the rest of storage, or holds nothing usable. Browsers
 * send this event only to the other tabs, never to the one that wrote (polish-sign-out D4).
 * Returns the function that stops listening.
 */
export function watchHeldToken(
  onChange: (held: HeldToken | null) => void,
  now: () => number,
  target: EventTarget = window,
): () => void {
  const listener = (event: Event) => {
    const { key, newValue } = event as StorageEvent

    if (key === HELD_TOKEN_KEY || key === null) {
      onChange(parseHeldToken(key === null ? null : newValue, now()))
    }
  }

  target.addEventListener('storage', listener)
  return () => target.removeEventListener('storage', listener)
}

function parseHeldToken(stored: string | null, now: number): HeldToken | null {
  if (!stored) {
    return null
  }

  try {
    const held = JSON.parse(stored) as Partial<HeldToken>

    if (
      typeof held.token !== 'string' ||
      typeof held.expiresAt !== 'number' ||
      typeof held.email !== 'string'
    ) {
      return null
    }

    return held.expiresAt > now ? (held as HeldToken) : null
  } catch {
    return null
  }
}

/** Keeps a token across reloads and tabs. */
export function holdToken(held: HeldToken): void {
  storage()?.setItem(HELD_TOKEN_KEY, JSON.stringify(held))
}

/** Forgets the held token. */
export function forgetToken(): void {
  storage()?.removeItem(HELD_TOKEN_KEY)
}

/**
 * Storage can be refused outright (a private window with storage blocked). Sign-in then lasts for
 * the page's life, which is a reload away from asking again, not a failure.
 */
function storage(): Storage | null {
  try {
    return window.localStorage
  } catch {
    return null
  }
}
