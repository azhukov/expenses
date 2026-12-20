import { LEDGER_ADDRESS_SETTING, parseLedgerAddress } from './ledgerAddress.ts'

/** The environment variable the serving server reads the Google OAuth client ID from. */
export const SIGN_IN_CLIENT_SETTING = 'GOOGLE_CLIENT_ID'

/** What `/config.js` sets on the page. */
export interface ServedConfig {
  apiUrl: string
  /** Absent where the client signs in no-one (add-google-sign-in D9). */
  googleClientId?: string
}

/**
 * The page's configuration, from the serving server's environment, read by `vite.config.ts` when a
 * dev or preview server starts. The ledger address is required and refused at startup when missing
 * or malformed. The client ID is optional: the ledger, not the client, decides whether sign-in is
 * required, and a client served without one says so when the ledger asks for it.
 */
export function servedConfig(read: (key: string) => string | undefined): ServedConfig {
  const apiUrl = parseLedgerAddress(read(LEDGER_ADDRESS_SETTING))
  const googleClientId = read(SIGN_IN_CLIENT_SETTING)?.trim()

  return googleClientId ? { apiUrl, googleClientId } : { apiUrl }
}
