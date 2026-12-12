import { createBrowserRouter, Navigate, type RouteObject } from 'react-router'

import { Capture } from './Capture'
import { Home } from './Home'
import { Settings } from './Settings'

/**
 * Home, capture, and the settings screen where unit aliases are managed and the ledger is cleared.
 * Routing is a router rather than a rendered component because the OS back gesture is the primary
 * navigation on a phone, so real history entries matter (D8).
 *
 * Exported apart from the router so that a test can drive the same table through a memory router.
 */
export const routes: RouteObject[] = [
  {
    path: '/',
    element: <Home />,
  },
  {
    path: '/capture',
    element: <Capture />,
  },
  {
    path: '/settings',
    element: <Settings />,
  },
  // Where the settings screen lived when it held only the units: a bookmark or a history entry
  // still arrives (receipt-design-identity, D7).
  {
    path: '/units',
    element: <Navigate to="/settings" replace />,
  },
]

export const router = createBrowserRouter(routes)
