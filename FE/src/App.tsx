import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider } from 'react-router'

import { SignInGate } from './auth/SignInGate'
import { startSignIn } from './auth/startSignIn'
import { ErrorBoundary } from './ErrorBoundary'
import { router } from './routes/routes'

/**
 * Returning from the camera app or from a backgrounded tab is the ordinary way to arrive at this
 * client, so refetching on focus is what keeps the list from answering "did I already log that?"
 * with stale data (D7).
 */
function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        refetchOnWindowFocus: true,
        retry: 1,
      },
    },
  })
}

const queryClient = createQueryClient()

// Once per page, before anything reads the ledger, so the first request is already signed.
const signIn = startSignIn(window.__EXPENSES_CONFIG__)

export function App() {
  return (
    <ErrorBoundary>
      <QueryClientProvider client={queryClient}>
        <SignInGate signIn={signIn}>
          <RouterProvider router={router} />
        </SignInGate>
      </QueryClientProvider>
    </ErrorBoundary>
  )
}
