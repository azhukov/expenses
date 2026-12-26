import type { ServedConfig } from './servedConfig'
import { signInSession } from './session'
import type { ErrorResponse } from './types'

/**
 * A failure reading the ledger, carrying the ledger's own words where it gave any. The client
 * deliberately has no error vocabulary of its own: replacing a specific message with a generic one
 * is how a user ends up told "something went wrong" about a problem the API had already named.
 */
export class LedgerError extends Error {
  /** The API's error code, or null where the failure never reached the API. */
  readonly code: string | null
  readonly status: number | null
  readonly correlationId: string | null
  /** The values the ledger named with its error — which purchase collided, say. Empty otherwise. */
  readonly fields: Record<string, unknown>

  constructor(
    message: string,
    options: {
      code?: string | null
      status?: number | null
      correlationId?: string | null
      fields?: Record<string, unknown>
    } = {},
  ) {
    super(message)
    this.name = 'LedgerError'
    this.code = options.code ?? null
    this.status = options.status ?? null
    this.correlationId = options.correlationId ?? null
    this.fields = options.fields ?? {}
  }
}

/** The ledger's code for a user who may use the ledger but not manage its users. */
export const NOT_ADMINISTRATOR = 'auth.not_administrator'

/** Refused because another member of the family recorded the purchase, and only they may change it. */
export const NOT_OWNER = 'purchase.not_owner'

/** The refusals of one action, not of the account: the user stays signed in after either. */
const ACTION_REFUSED = new Set<string | null>([NOT_ADMINISTRATOR, NOT_OWNER])

declare global {
  interface Window {
    /** Set by `/config.js`, which the server serving the client writes from its own environment. */
    __EXPENSES_CONFIG__?: ServedConfig
  }
}

/**
 * The absolute URL of one ledger path, under the address the serving server was started with. Read
 * on every call rather than once at import, so nothing holds an address the page was not given.
 * Absent only where a host served the bundle without `/config.js`, and that is named rather than
 * left to fail as a request to nowhere.
 */
export function ledgerUrl(path: string): string {
  const address = window.__EXPENSES_CONFIG__?.apiUrl

  if (!address) {
    throw new LedgerError('The ledger address is not configured.')
  }

  return `${address}${path}`
}

function isErrorResponse(body: unknown): body is ErrorResponse {
  return (
    typeof body === 'object' &&
    body !== null &&
    typeof (body as ErrorResponse).message === 'string' &&
    typeof (body as ErrorResponse).code === 'string'
  )
}

/**
 * One typed GET. Anything richer than this would be abstracting over a second backend that does
 * not exist.
 */
export async function read<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await ledgerFetch(path, {
    headers: { accept: 'application/json' },
    ...init,
  })

  if (!response.ok) {
    throw await failureOf(response)
  }

  return (await response.json()) as T
}

/**
 * One GET whose body is a file rather than JSON, returned as the bytes the ledger sent. A failure is
 * still reported as {@link read} reports one, because the ledger answers a rejected request in its
 * usual JSON error shape whatever was asked for.
 */
export async function readBlob(path: string, accept: string): Promise<Blob> {
  const response = await ledgerFetch(path, { headers: { accept } })

  if (!response.ok) {
    throw await failureOf(response)
  }

  return response.blob()
}

/**
 * The failure side of a response, in the ledger's own words where it gave any. Shared by every
 * call that talks to the API, so that a write never grows an error vocabulary a read does not have.
 */
export async function failureOf(response: Response): Promise<LedgerError> {
  const body: unknown = await response.json().catch(() => null)

  if (isErrorResponse(body)) {
    return new LedgerError(body.message, {
      code: body.code,
      status: response.status,
      correlationId: body.correlationId ?? null,
      fields: body.fields ?? {},
    })
  }

  return new LedgerError('The ledger could not be read.', { status: response.status })
}

/**
 * One typed JSON POST, the write counterpart of {@link read}. Multipart uploads do not come
 * through here: a body that is not JSON is a different call, not a parameter of this one.
 */
export async function send<T>(path: string, body: unknown, init?: RequestInit): Promise<T> {
  const response = await ledgerFetch(path, {
    method: 'POST',
    headers: { accept: 'application/json', 'content-type': 'application/json' },
    body: JSON.stringify(body),
    ...init,
  })

  if (!response.ok) {
    throw await failureOf(response)
  }

  return (await response.json()) as T
}

/**
 * Every request the client sends the ledger goes through here, so that signing it and recovering
 * from a refusal happen in one place (add-google-sign-in D6). Resolves with the ledger's response,
 * successful or not; callers judge it as before.
 *
 * - The held token, if any, travels as a bearer credential.
 * - A 401 asks sign-in for a new token, silently first and then from the user over the current
 *   screen, and repeats the request once with the same body. A second 401 ends the session.
 * - A 403 tells sign-in that this account may not use the ledger (`auth.forbidden`), unless it is
 *   `auth.not_administrator`: that user may use the ledger and stays signed in, but may not manage
 *   users (add-users-screen D3). `purchase.not_owner` is exempt for the same reason (add-families).
 *   None is repeated.
 * - A 401 where the client signs in no-one is reported as missing configuration, because no amount
 *   of retrying will fix it.
 */
export async function ledgerFetch(path: string, init: RequestInit): Promise<Response> {
  const url = ledgerUrl(path)
  const session = signInSession()
  let response = await attempt(url, init, session?.token() ?? null)

  if (response.status === 401) {
    if (!session) {
      const refusal = await failureOf(response)
      throw new LedgerError('Sign-in is not configured for this client.', {
        code: refusal.code,
        status: 401,
        correlationId: refusal.correlationId,
      })
    }

    const renewed = (await session.renew()) ?? (await session.askUser())

    if (renewed) {
      response = await attempt(url, init, renewed)

      if (response.status === 401) {
        session.expired()
      }
    }
  }

  // Read from a clone: the caller still reads the body to report the failure.
  if (
    response.status === 403 &&
    session &&
    !ACTION_REFUSED.has((await failureOf(response.clone())).code)
  ) {
    session.forbidden()
  }

  return response
}

/** One attempt, with the token added to the headers the call already sends. */
async function attempt(url: string, init: RequestInit, token: string | null): Promise<Response> {
  const headers = token
    ? { ...Object.fromEntries(new Headers(init.headers)), authorization: `Bearer ${token}` }
    : init.headers

  try {
    return await fetch(url, { ...init, headers })
  } catch {
    throw new LedgerError('The ledger could not be reached.')
  }
}
