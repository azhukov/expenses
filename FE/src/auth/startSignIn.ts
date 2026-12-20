import type { ServedConfig } from '../api/servedConfig'
import { setSignInSession } from '../api/session'

import { deferredGoogleIdentity, loadGoogleIdentity, type GoogleIdentity } from './googleIdentity'
import { SignIn } from './signIn'

/**
 * The client's sign-in, from the configuration `/config.js` served, handed to the ledger calls as
 * the session they sign with. Null, and nothing handed over, where no client ID was served: the
 * client then signs in no-one (add-google-sign-in D9).
 */
export function startSignIn(
  config: ServedConfig | undefined,
  google: () => GoogleIdentity = () => deferredGoogleIdentity(loadGoogleIdentity()),
): SignIn | null {
  const clientId = config?.googleClientId

  if (!clientId) {
    setSignInSession(null)
    return null
  }

  const signIn = new SignIn(clientId, google())
  setSignInSession(signIn)
  return signIn
}
