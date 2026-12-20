import { createContext } from 'react'

import type { SignIn } from './signIn'

/** The client's sign-in, or null where no client ID was served and nobody signs in. */
export const SignInContext = createContext<SignIn | null>(null)
