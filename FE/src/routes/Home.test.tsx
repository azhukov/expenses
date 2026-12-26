import { QueryClient, QueryClientProvider, type UseQueryResult } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider, useParams } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { LedgerError } from '../api/client'
import {
  useCategories,
  useMerchants,
  useMyAccount,
  usePurchases,
  useReviewQueue,
} from '../api/queries'
import { setSignInSession } from '../api/session'
import type { AccountView, ExpenseView, MerchantView, PurchaseView } from '../api/types'
import { SignIn } from '../auth/signIn'
import { SignInGate } from '../auth/SignInGate'
import { FakeGoogle, idToken } from '../test/signInFakes'

import { Capture } from './Capture'
import { Home } from './Home'

vi.mock('../api/queries', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/queries')>()),
  usePurchases: vi.fn(),
  useReviewQueue: vi.fn(),
  useMerchants: vi.fn(),
  useCategories: vi.fn(),
  useMyAccount: vi.fn(),
}))

vi.mock('../api/reads', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/reads')>()),
  exportPurchases: vi.fn(),
}))

const { exportPurchases } = await import('../api/reads')

const now = new Date()

function inThisMonth(day: number, hour = 10): string {
  const month = String(now.getMonth() + 1).padStart(2, '0')
  const dayOfMonth = String(day).padStart(2, '0')

  return `${now.getFullYear()}-${month}-${dayOfMonth}T${String(hour).padStart(2, '0')}:00:00`
}

/** A wall-clock timestamp `days` before today, as the ledger writes one: no offset. */
function daysAgo(days: number, hour = 10): string {
  const day = new Date(now.getFullYear(), now.getMonth(), now.getDate() - days)
  const pad = (value: number) => String(value).padStart(2, '0')

  return `${day.getFullYear()}-${pad(day.getMonth() + 1)}-${pad(day.getDate())}T${pad(hour)}:00:00`
}

function expense(id: number): ExpenseView {
  return {
    id,
    description: 'Something',
    quantity: 1,
    amount: 1.2,
    unitId: null,
    unitPrice: null,
    categoryId: null,
    categoryRaw: null,
    unitRaw: null,
    listUnitPrice: null,
    discountAmount: null,
    discountPercentage: null,
  }
}

function purchase(overrides: Partial<PurchaseView>): PurchaseView {
  return {
    id: 1,
    occurredAt: inThisMonth(2),
    amount: 10,
    merchantId: null,
    merchantRaw: null,
    hasReceiptImage: false,
    fiscal: null,
    expenses: [],
    totalSaving: 0,
    savingPercentage: null,
    extractionState: null,
    recordedBy: 'owner@example.com',
    isMine: true,
    alsoRecordedBy: null,
    ...overrides,
  }
}

const merchants: MerchantView[] = [
  { id: 7, name: 'Mercadona', taxId: null, parentId: null, parentName: null, isActive: true },
]

const purchases: PurchaseView[] = [
  purchase({
    id: 3,
    occurredAt: inThisMonth(3, 21),
    amount: 30.25,
    merchantId: 7,
    merchantRaw: 'MERCADONA S.A.',
    hasReceiptImage: true,
    extractionState: 'Extracted',
    expenses: [expense(1), expense(2)],
  }),
  purchase({ id: 2, occurredAt: inThisMonth(2), amount: 12.5, merchantRaw: 'CAFE BAR PEPE' }),
  purchase({ id: 1, occurredAt: inThisMonth(1), amount: 7 }),
]

type PurchasesQuery = ReturnType<typeof usePurchases>
type ReferenceQuery = ReturnType<typeof useMerchants>

const refetch = vi.fn()

function purchasesQuery(state: Partial<PurchasesQuery>): PurchasesQuery {
  return {
    data: undefined,
    isPending: false,
    isError: false,
    error: null,
    refetch,
    ...state,
  } as unknown as PurchasesQuery
}

function referenceQuery<T>(state: Partial<UseQueryResult<T[], Error>>): UseQueryResult<T[], Error> {
  return {
    data: undefined,
    isPending: false,
    isError: false,
    error: null,
    ...state,
  } as unknown as UseQueryResult<T[], Error>
}

function givenPurchases(state: Partial<PurchasesQuery>) {
  vi.mocked(usePurchases).mockReturnValue(purchasesQuery(state))
}

function givenMerchants(state: Partial<ReferenceQuery>) {
  vi.mocked(useMerchants).mockReturnValue(referenceQuery(state))
}

function PurchaseRoute() {
  return <p>Purchase {useParams().id}</p>
}

function givenReviewQueue(data: PurchaseView[]) {
  vi.mocked(useReviewQueue).mockReturnValue(purchasesQuery({ data }))
}

function givenAccount(state: Partial<UseQueryResult<AccountView, Error>>) {
  vi.mocked(useMyAccount).mockReturnValue({
    data: undefined,
    isPending: false,
    isError: false,
    error: null,
    ...state,
  } as unknown as UseQueryResult<AccountView, Error>)
}

const alone: AccountView = {
  email: 'owner@example.com',
  isAdmin: false,
  hasMcpKey: false,
  family: null,
}

function homeRouter() {
  return createMemoryRouter(
    [
      { path: '/', element: <Home /> },
      { path: '/capture', element: <Capture /> },
      { path: '/settings', element: <p>Settings screen</p> },
      { path: '/review', element: <p>Review queue</p> },
      { path: '/purchases/:id', element: <PurchaseRoute /> },
    ],
    { initialEntries: ['/'] },
  )
}

function renderHome() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })

  return render(
    <QueryClientProvider client={client}>
      <RouterProvider router={homeRouter()} />
    </QueryClientProvider>,
  )
}

function captureControl() {
  return screen.getByRole('link', { name: /capture a receipt/i })
}

beforeEach(() => {
  refetch.mockReset()
  givenPurchases({ data: purchases })
  givenMerchants({ data: merchants })
  givenReviewQueue([])
  givenAccount({ data: alone })
  vi.mocked(useCategories).mockReturnValue(referenceQuery({ data: [] }))
})

afterEach(() => {
  vi.clearAllMocks()
})

describe('Capture is reachable on arrival', () => {
  it('shows the capture action', () => {
    renderHome()

    expect(captureControl()).toBeInTheDocument()
  })

  /**
   * The requirement is that nothing is as prominent as capture, not that nothing else exists. This
   * used to assert capture was the only control; the units screen added a second one, clearing the
   * ledger a third (add-clear-all-expenses), and exporting it a fourth (add-csv-export). Clearing
   * then moved to the settings screen (receipt-design-identity), which leaves two quiet tools,
   * Settings and Export, both kept out of the dock. The list's entries became links to their
   * purchases (add-purchase-review-and-edit); they are the list itself, not tools beside capture,
   * so they are not counted here.
   */
  it('gives no other control the prominence of capture', () => {
    const { container } = renderHome()

    const recent = screen.getByTestId('recent')
    const controls = [
      ...container.querySelectorAll('button, a, input, select, textarea, [role="button"]'),
    ].filter(control => !recent.contains(control))
    const dock = screen.getByTestId('capture-dock')
    const tools = screen.getByRole('navigation')

    expect(controls).toHaveLength(3)
    expect(controls).toContain(captureControl())
    expect(within(tools).getByRole('link', { name: /settings/i })).toBeInTheDocument()
    expect(within(tools).getByRole('button', { name: /export/i })).toBeInTheDocument()
    expect(within(dock).queryByRole('link', { name: /settings/i })).not.toBeInTheDocument()
    expect(within(dock).queryByRole('button', { name: /export/i })).not.toBeInTheDocument()
  })
})

describe('Unit aliases can be managed from the client', () => {
  it('The units screen is reachable from home: a control leads to the settings screen', async () => {
    renderHome()

    await userEvent.click(screen.getByRole('link', { name: /settings/i }))

    expect(await screen.findByText('Settings screen')).toBeInTheDocument()
  })
})

describe('The ledger can be exported from the home screen', () => {
  it('offers an "Export" control alongside the other tools', () => {
    renderHome()

    expect(
      within(screen.getByRole('navigation')).getByRole('button', { name: /export/i }),
    ).toBeInTheDocument()
  })

  it('opens an export step and downloads nothing by itself', async () => {
    renderHome()

    await userEvent.click(screen.getByRole('button', { name: /export/i }))

    expect(screen.getByRole('dialog', { name: /export/i })).toBeInTheDocument()
    expect(exportPurchases).not.toHaveBeenCalled()
  })

  it('closes the export step when cancelled', async () => {
    renderHome()

    await userEvent.click(screen.getByRole('button', { name: /export/i }))
    await userEvent.click(screen.getByRole('button', { name: /cancel/i }))

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(exportPurchases).not.toHaveBeenCalled()
  })
})

/**
 * The four tests that cleared the ledger from here (add-clear-all-expenses) moved to
 * Settings.test.tsx with the control itself (receipt-design-identity): the confirmation step is the
 * same, only the screen that opens it changed.
 */
describe('The home screen offers no way to clear', () => {
  it('has no "Clear all" control, and a control leads to the settings screen', () => {
    renderHome()

    expect(screen.queryByRole('button', { name: /clear all/i })).not.toBeInTheDocument()
    expect(
      within(screen.getByRole('navigation')).getByRole('link', { name: /settings/i }),
    ).toBeInTheDocument()
  })
})

describe('Capture survives a failure to read the ledger', () => {
  it('keeps the capture action when purchases could not be read', () => {
    givenPurchases({ isError: true, error: new LedgerError('The ledger could not be reached.') })

    renderHome()

    expect(captureControl()).toBeInTheDocument()
  })

  it('keeps the capture action while purchases are loading', () => {
    givenPurchases({ isPending: true })

    renderHome()

    expect(captureControl()).toBeInTheDocument()
  })
})

describe('Loading is visible', () => {
  it('says it is loading before data arrives', () => {
    givenPurchases({ isPending: true })

    renderHome()

    expect(screen.getByRole('status')).toHaveTextContent(/loading/i)
  })
})

describe('An empty ledger', () => {
  it('states that nothing has been recorded yet, with capture present', () => {
    givenPurchases({ data: [] })

    renderHome()

    expect(screen.getByText(/nothing recorded yet/i)).toBeInTheDocument()
    expect(captureControl()).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('reports the total as zero rather than omitting it', () => {
    givenPurchases({ data: [] })

    renderHome()

    expect(screen.getByText('€0.00')).toBeInTheDocument()
  })
})

describe('The month is the whole family’s, for someone in one', () => {
  const shared = [
    purchase({ id: 5, amount: 120, merchantRaw: 'MARKET' }),
    purchase({
      id: 6,
      amount: 80,
      merchantRaw: 'BAKERY',
      recordedBy: 'ana@example.com',
      isMine: false,
    }),
  ]

  function monthHeader() {
    return screen.getByTestId('month-header')
  }

  it('A member of a family', () => {
    givenPurchases({ data: shared })
    givenAccount({ data: { ...alone, family: { id: 1, name: 'Home' } } })

    renderHome()

    expect(vi.mocked(usePurchases)).toHaveBeenCalledWith(expect.anything(), 'family')
    expect(within(monthHeader()).getByText('Home')).toBeInTheDocument()
    expect(within(monthHeader()).getByText('€200.00')).toBeInTheDocument()
    expect(within(monthHeader()).getByText(/your share/i)).toBeInTheDocument()
    expect(within(monthHeader()).getByText('€120.00')).toBeInTheDocument()
  })

  it('A user without a family', () => {
    renderHome()

    expect(within(monthHeader()).getByText('€49.75')).toBeInTheDocument()
    expect(within(monthHeader()).getByText('This month')).toBeInTheDocument()
    expect(within(monthHeader()).queryByText(/share/i)).not.toBeInTheDocument()
  })

  it('The family cannot be read', () => {
    givenPurchases({ data: shared })
    givenAccount({ isError: true, error: new LedgerError('The ledger could not be reached.') })

    renderHome()

    expect(within(monthHeader()).getByText('This month')).toBeInTheDocument()
    expect(within(monthHeader()).getByText('€120.00')).toBeInTheDocument()
    expect(within(monthHeader()).queryByText('€200.00')).not.toBeInTheDocument()
  })

  it('A family member’s purchase is named as theirs', () => {
    givenPurchases({ data: shared })

    renderHome()

    expect(screen.getByRole('link', { name: /bakery/i })).toHaveTextContent('ana')
    expect(screen.getByRole('link', { name: /market/i })).not.toHaveTextContent('owner')
  })

  it('A receipt both members had recorded is marked', () => {
    givenPurchases({
      data: [purchase({ id: 7, merchantRaw: 'MARKET', alsoRecordedBy: 'ana@example.com' })],
    })

    renderHome()

    expect(screen.getByRole('link', { name: /market/i })).toHaveTextContent('Recorded twice')
  })
})

describe('Recent purchases are shown', () => {
  it('lists them most recent first', () => {
    renderHome()

    const rows = screen.getAllByRole('listitem')

    expect(within(rows[0]).getByText('Mercadona')).toBeInTheDocument()
    expect(within(rows[1]).getByText('CAFE BAR PEPE')).toBeInTheDocument()
    expect(within(rows[2]).getByText(/unknown merchant/i)).toBeInTheDocument()
  })

  it('shows a merchant, an amount and its number of expense lines, under the heading of the day it occurred', () => {
    renderHome()

    const row = screen.getAllByRole('listitem')[0]
    const day = row.closest('section')

    expect(within(row).getByText('Mercadona')).toBeInTheDocument()
    expect(within(row).getByText('€30.25')).toBeInTheDocument()
    expect(within(row).getByText(/2 lines/i)).toBeInTheDocument()
    expect(day).not.toBeNull()
    expect(within(day!).getByRole('heading')).not.toBeEmptyDOMElement()
  })

  it('shows the month total', () => {
    renderHome()

    expect(screen.getByText('€49.75')).toBeInTheDocument()
  })
})

describe('Purchases are grouped by day', () => {
  beforeEach(() => {
    givenPurchases({
      data: [
        purchase({ id: 3, occurredAt: daysAgo(0, 11), merchantRaw: 'VOLI' }),
        purchase({ id: 2, occurredAt: daysAgo(0, 8), merchantRaw: 'HDL PHARMACY' }),
        purchase({ id: 1, occurredAt: daysAgo(1), merchantRaw: 'IDEA' }),
      ],
    })
  })

  it('lists two of today\'s purchases under one "Today" heading and yesterday\'s under "Yesterday"', () => {
    renderHome()

    const today = screen.getByRole('region', { name: 'Today' })
    const yesterday = screen.getByRole('region', { name: 'Yesterday' })

    expect(within(today).getAllByRole('listitem')).toHaveLength(2)
    expect(within(today).getByText('VOLI')).toBeInTheDocument()
    expect(within(today).getByText('HDL PHARMACY')).toBeInTheDocument()
    expect(within(yesterday).getAllByRole('listitem')).toHaveLength(1)
    expect(within(yesterday).getByText('IDEA')).toBeInTheDocument()
  })

  it('repeats the day in no entry', () => {
    renderHome()

    for (const row of screen.getAllByRole('listitem')) {
      expect(within(row).queryByText(/today|yesterday/i)).not.toBeInTheDocument()
    }
  })
})

describe('A recent date is described in relative terms', () => {
  it('lists a purchase from today under a heading that says today', () => {
    givenPurchases({ data: [purchase({ id: 1, occurredAt: daysAgo(0), merchantRaw: 'VOLI' })] })

    renderHome()

    expect(screen.getByRole('heading', { name: 'Today' })).toBeInTheDocument()
  })
})

describe('An older date is shown as a date', () => {
  it('lists a purchase from more than a day ago under a heading that shows the date', () => {
    givenPurchases({ data: [purchase({ id: 1, occurredAt: daysAgo(5), merchantRaw: 'VOLI' })] })

    renderHome()

    const heading = screen.getByRole('heading', { name: /\d{4}$/ })

    expect(heading).not.toHaveTextContent(/today|yesterday/i)
  })
})

describe('A purchase carrying a receipt is distinguishable', () => {
  it('marks the entry that has one and not the entry that has none', () => {
    renderHome()

    const rows = screen.getAllByRole('listitem')

    expect(within(rows[0]).getByText(/receipt/i)).toBeInTheDocument()
    expect(within(rows[1]).queryByText(/receipt/i)).not.toBeInTheDocument()
  })

  it('marks a purchase read from its fiscal code alone, which has no image', () => {
    givenPurchases({
      data: [
        purchase({
          id: 9,
          merchantRaw: 'MEGAPROMET',
          hasReceiptImage: false,
          extractionState: 'Extracted',
          fiscal: {
            ikofSupplied: '32AA324CFF5030271E16D59F7F8EF636',
            ikofExtracted: null,
            jikrSupplied: null,
            jikrExtracted: 'a1b2c3d4-0000-0000-0000-000000000000',
            extractedSource: 'RetrievedFromService',
            payload: 'https://mapr.tax.gov.me/ic/#/verify?iic=32AA324CFF5030271E16D59F7F8EF636',
            payloadSource: 'SuppliedAtUpload',
            corroboration: 'Unverified',
          },
        }),
      ],
    })

    renderHome()

    expect(within(screen.getByRole('listitem')).getByText(/receipt/i)).toBeInTheDocument()
  })
})

/*
 * "Entries are not controls" was removed by add-purchase-review-and-edit: entries were inert because
 * there was no purchase screen to open, and now there is. Its replacement is below.
 */
describe('Entries open the purchase', () => {
  it('makes every entry a link', () => {
    renderHome()

    for (const row of screen.getAllByRole('listitem')) {
      expect(within(row).getByRole('link')).toBeInTheDocument()
    }
  })

  it('opens the purchase when an entry is tapped', async () => {
    renderHome()

    await userEvent.click(screen.getByRole('link', { name: /Mercadona/ }))

    expect(await screen.findByText('Purchase 3')).toBeInTheDocument()
  })

  it('opens the purchase from the keyboard', async () => {
    renderHome()

    screen.getByRole('link', { name: /Mercadona/ }).focus()
    await userEvent.keyboard('{Enter}')

    expect(await screen.findByText('Purchase 3')).toBeInTheDocument()
  })
})

describe('Purchases needing review exist', () => {
  it('reports how many there are, counting one from an earlier month', () => {
    givenReviewQueue([
      purchase({ id: 5, hasReceiptImage: true, extractionState: 'NeedsReview' }),
      purchase({
        id: 6,
        occurredAt: '2020-01-15T10:00:00',
        hasReceiptImage: true,
        extractionState: 'NeedsReview',
      }),
    ])

    renderHome()

    expect(screen.getByText(/2 receipts need review/i)).toBeInTheDocument()
  })

  it('names the single one in the singular', () => {
    givenReviewQueue([purchase({ id: 5, hasReceiptImage: true, extractionState: 'NeedsReview' })])

    renderHome()

    expect(screen.getByText(/1 receipt needs review/i)).toBeInTheDocument()
  })

  it('opens the review queue from the report', async () => {
    givenReviewQueue([purchase({ id: 5, hasReceiptImage: true, extractionState: 'NeedsReview' })])

    renderHome()
    await userEvent.click(screen.getByRole('link', { name: /1 receipt needs review/i }))

    expect(await screen.findByText('Review queue')).toBeInTheDocument()
  })
})

describe('Nothing needs review', () => {
  it('shows nothing in its place rather than a zero', () => {
    // A purchase of this month that needs review is not the queue's concern if the queue is empty:
    // the count comes from the queue alone, so the two can never disagree.
    givenPurchases({
      data: [purchase({ id: 5, hasReceiptImage: true, extractionState: 'NeedsReview' })],
    })

    renderHome()

    expect(screen.queryByText(/needs? review/i)).not.toBeInTheDocument()
  })
})

describe('No breakdown accompanies the total', () => {
  it('renders no chart, category breakdown or period comparison', () => {
    const { container } = renderHome()

    expect(container.querySelector('svg, canvas')).toBeNull()
    expect(screen.queryByText(/last month|previous month|compared/i)).not.toBeInTheDocument()
    expect(screen.queryByText(/breakdown|by category/i)).not.toBeInTheDocument()
  })
})

describe('The ledger cannot be reached', () => {
  it('reports the failure, offers a retry, and keeps capture usable', () => {
    givenPurchases({ isError: true, error: new LedgerError('The ledger could not be reached.') })

    renderHome()

    expect(screen.getByRole('alert')).toHaveTextContent(/could not be loaded/i)
    expect(screen.getByRole('button', { name: /try again/i })).toBeInTheDocument()
    expect(captureControl()).toBeInTheDocument()
  })
})

describe('The ledger reports a specific error', () => {
  it('shows the message the ledger sent rather than a generic one', () => {
    givenPurchases({
      isError: true,
      error: new LedgerError('The requested range is not a range.', {
        code: 'purchase.invalid_range',
      }),
    })

    renderHome()

    const failure = screen.getByRole('alert')

    expect(failure).toHaveTextContent('The requested range is not a range.')
    expect(failure).not.toHaveTextContent('purchase.invalid_range')
  })
})

describe('Retrying succeeds', () => {
  it('asks the ledger again and then shows the purchases with no failure reported', async () => {
    givenPurchases({ isError: true, error: new LedgerError('The ledger could not be reached.') })

    const { rerender } = renderHome()

    await userEvent.click(screen.getByRole('button', { name: /try again/i }))

    expect(refetch).toHaveBeenCalled()

    givenPurchases({ data: purchases })
    rerender(<RouterProvider router={homeRouter()} />)

    expect(await screen.findByText('Mercadona')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

describe('Reference data cannot be read', () => {
  it('still lists purchases on their verbatim text and reports no ledger failure', () => {
    givenMerchants({ isError: true, error: new LedgerError('The ledger could not be reached.') })

    renderHome()

    expect(screen.getByText('MERCADONA S.A.')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(captureControl()).toBeInTheDocument()
  })
})

describe('The home screen names the signed-in account', () => {
  function renderSignedInAs(email: string) {
    const google = new FakeGoogle()
    const signIn = new SignIn('client.apps.googleusercontent.com', google)
    setSignInSession(signIn)
    google.issue(idToken(email, Date.now() + 3_600_000))

    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })

    return render(
      <QueryClientProvider client={client}>
        <SignInGate signIn={signIn}>
          <RouterProvider router={homeRouter()} />
        </SignInGate>
      </QueryClientProvider>,
    )
  }

  afterEach(() => {
    setSignInSession(null)
    localStorage.clear()
  })

  it('the account is named on the home screen', () => {
    renderSignedInAs('owner@example.com')

    expect(screen.getByTestId('account')).toHaveTextContent(/^owner$/)
    expect(screen.queryByText('owner@example.com')).not.toBeInTheDocument()
  })

  it('names the account as text, not as a control', () => {
    renderSignedInAs('owner@example.com')

    const name = screen.getByTestId('account')
    expect(name.closest('a, button')).toBeNull()
  })

  it('no sign-in, no name', () => {
    renderHome()

    expect(screen.queryByTestId('account')).not.toBeInTheDocument()
  })
})
