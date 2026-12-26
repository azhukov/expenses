import { createBrowserRouter, Navigate, type RouteObject } from 'react-router'

import { Capture } from './Capture'
import { EditPurchase } from './EditPurchase'
import { Home } from './Home'
import { PurchaseScreen } from './PurchaseScreen'
import { ReviewQueue } from './ReviewQueue'
import { Settings } from './Settings'
import { Users } from './Users'

/**
 * Home, capture, the settings screen where unit aliases are managed and the ledger is cleared, and
 * the users an administrator manages, the review queue, a purchase's screen and the form that edits it.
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
  {
    path: '/settings/users',
    element: <Users />,
  },
  {
    path: '/review',
    element: <ReviewQueue />,
  },
  {
    path: '/purchases/:id',
    element: <PurchaseScreen />,
  },
  {
    path: '/purchases/:id/edit',
    element: <EditPurchase />,
  },
  // Where the settings screen lived when it held only the units: a bookmark or a history entry
  // still arrives (receipt-design-identity, D7).
  {
    path: '/units',
    element: <Navigate to="/settings" replace />,
  },
]

export const router = createBrowserRouter(routes)
