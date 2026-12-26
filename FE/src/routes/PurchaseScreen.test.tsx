import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { LedgerError } from '../api/client'
import type { CategoryView, MerchantView, PurchaseView, UnitView } from '../api/types'
import { PurchaseScreen } from './PurchaseScreen'

vi.mock('../api/reads', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/reads')>()),
  getPurchase: vi.fn(),
  getReceiptImage: vi.fn(),
  listMerchants: vi.fn(),
  listCategories: vi.fn(),
  listUnits: vi.fn(),
}))

vi.mock('../api/writes', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/writes')>()),
  deletePurchase: vi.fn(),
  markPurchaseReviewed: vi.fn(),
}))

const { getPurchase, getReceiptImage, listMerchants, listCategories, listUnits } =
  await import('../api/reads')
const { deletePurchase, markPurchaseReviewed } = await import('../api/writes')

/**
 * Scenarios from add-purchase-review-and-edit, browser-client: "A purchase can be opened from the
 * list" ("Opening a purchase", "The receipt image is shown", "Going back"); "A purchase that cannot
 * be read is reported on its screen" ("The purchase no longer exists", "The ledger can be reached");
 * "A purchase needing review can be accepted unchanged" ("Accepting a purchase", "Not offered when
 * nothing needs review"); "A purchase can be deleted after confirmation" ("Confirming a delete",
 * "Cancelling a delete", "A delete fails").
 */
const merchants: MerchantView[] = [
  { id: 7, name: 'Aroma', taxId: '02440261', parentId: null, parentName: null, isActive: true },
]

const categories: CategoryView[] = [
  {
    id: 3,
    code: 'FOOD',
    name: 'Food',
    parentId: null,
    parentCode: null,
    isSystem: true,
    isActive: true,
  },
]

const units: UnitView[] = [
  { id: 1, code: 'PCS', name: 'Piece', symbol: 'pcs', kind: 'Count', isActive: true, aliases: [] },
]

function saved(overrides: Partial<PurchaseView> = {}): PurchaseView {
  return {
    id: 42,
    occurredAt: '2026-08-19T14:03:00',
    amount: 3.5,
    merchantId: 7,
    merchantRaw: 'AROMA MARKET 034',
    hasReceiptImage: true,
    fiscal: null,
    expenses: [
      {
        id: 1,
        description: 'JAJA',
        quantity: 10,
        amount: 2.5,
        unitId: 1,
        unitPrice: 0.25,
        categoryId: 3,
        categoryRaw: null,
        unitRaw: 'KOM',
        listUnitPrice: null,
        discountAmount: null,
        discountPercentage: null,
      },
      {
        id: 2,
        description: 'HLJEB',
        quantity: 1,
        amount: 1,
        unitId: 1,
        unitPrice: null,
        categoryId: null,
        categoryRaw: null,
        unitRaw: null,
        listUnitPrice: null,
        discountAmount: null,
        discountPercentage: null,
      },
    ],
    totalSaving: 0,
    savingPercentage: null,
    extractionState: 'Extracted',
    recordedBy: 'owner@example.com',
    isMine: true,
    alsoRecordedBy: null,
    ...overrides,
  }
}

beforeEach(() => {
  vi.mocked(listMerchants).mockResolvedValue(merchants)
  vi.mocked(listCategories).mockResolvedValue(categories)
  vi.mocked(listUnits).mockResolvedValue(units)
  vi.mocked(getReceiptImage).mockResolvedValue(new Blob(['jpeg'], { type: 'image/jpeg' }))
  // jsdom has no object URLs; the screen's own use of them is what is under test.
  URL.createObjectURL = vi.fn(() => 'blob:receipt-42')
  URL.revokeObjectURL = vi.fn()
})

afterEach(() => {
  vi.resetAllMocks()
})

function show(purchase: PurchaseView | Error, from = '/review') {
  if (purchase instanceof Error) {
    vi.mocked(getPurchase).mockRejectedValue(purchase)
  } else {
    vi.mocked(getPurchase).mockResolvedValue(purchase)
  }

  const router = createMemoryRouter(
    [
      { path: '/', element: <p>Home screen</p> },
      { path: '/review', element: <p>Review queue</p> },
      { path: '/purchases/:id', element: <PurchaseScreen /> },
      { path: '/purchases/:id/edit', element: <p>Edit screen</p> },
    ],
    { initialEntries: [from, '/purchases/42'], initialIndex: 1 },
  )
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })

  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )

  return router
}

describe('Opening a purchase', () => {
  it('shows its date, merchant, amount and every line', async () => {
    show(saved())

    expect(await screen.findByRole('heading', { name: 'Aroma' })).toBeInTheDocument()
    expect(screen.getByText('19 Aug 2026, 14:03')).toBeInTheDocument()
    expect(screen.getByTestId('purchase-amount')).toHaveTextContent('€3.50')

    const lines = screen.getAllByTestId('purchase-line')
    expect(lines).toHaveLength(2)
    expect(within(lines[0]).getByText('JAJA')).toBeInTheDocument()
    expect(within(lines[0]).getByText('10 pcs')).toBeInTheDocument()
    expect(within(lines[0]).getByText('Food')).toBeInTheDocument()
    expect(within(lines[0]).getByText('€2.50')).toBeInTheDocument()
    expect(within(lines[1]).getByText('Uncategorised')).toBeInTheDocument()
  })

  // The image used to be pointed at the ledger directly. It is now fetched with the sign-in token
  // and shown from the bytes, because an <img> cannot carry the token (add-google-sign-in D8).
  it('shows the receipt image', async () => {
    show(saved())

    const image = await screen.findByRole('img', { name: 'Receipt' })
    expect(image).toHaveAttribute('src', 'blob:receipt-42')
    expect(getReceiptImage).toHaveBeenCalledWith(42)
  })

  it('an image that fails to load is reported in place', async () => {
    vi.mocked(getReceiptImage).mockRejectedValue(
      new LedgerError('The ledger could not be reached.'),
    )
    show(saved())

    expect(await screen.findByText(/the receipt image could not be loaded/i)).toBeInTheDocument()
    expect(screen.queryByRole('img', { name: 'Receipt' })).not.toBeInTheDocument()
    expect(screen.getByTestId('purchase-amount')).toHaveTextContent('€3.50')
    expect(screen.getAllByTestId('purchase-line')).toHaveLength(2)
  })

  it('shows no image and no space for one when only a fiscal identity was kept', async () => {
    show(saved({ hasReceiptImage: false }))

    await screen.findByRole('heading', { name: 'Aroma' })
    expect(screen.queryByRole('img', { name: 'Receipt' })).not.toBeInTheDocument()
    expect(screen.queryByTestId('receipt-frame')).not.toBeInTheDocument()
  })

  it('goes back to the list it was opened from', async () => {
    show(saved(), '/review')

    await userEvent.click(await screen.findByRole('button', { name: /back/i }))

    expect(await screen.findByText('Review queue')).toBeInTheDocument()
  })

  it('offers Edit, leading to the edit form', async () => {
    show(saved())

    await userEvent.click(await screen.findByRole('link', { name: 'Edit' }))

    expect(await screen.findByText('Edit screen')).toBeInTheDocument()
  })
})

describe('A purchase that cannot be read', () => {
  it('says plainly that a deleted purchase no longer exists, with a way home', async () => {
    show(
      new LedgerError('There is no purchase with identifier 42.', {
        code: 'purchase.not_found',
        status: 404,
      }),
    )

    expect(await screen.findByText('This purchase no longer exists.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('link', { name: /home/i }))
    expect(await screen.findByText('Home screen')).toBeInTheDocument()
  })

  it('reports any other failure and offers a retry', async () => {
    show(new LedgerError('The ledger could not be reached.'))

    expect(await screen.findByRole('alert')).toHaveTextContent('The ledger could not be reached.')

    vi.mocked(getPurchase).mockResolvedValue(saved())
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByRole('heading', { name: 'Aroma' })).toBeInTheDocument()
  })
})

describe('Accepting a purchase that needs review', () => {
  it('says why it needs checking and marks it reviewed on "Looks right"', async () => {
    show(saved({ extractionState: 'NeedsReview' }))
    // The ledger holds it reviewed from then on, so a read afterwards says so too.
    vi.mocked(markPurchaseReviewed).mockImplementation(async () => {
      const reviewed = saved({ extractionState: 'Reviewed' })
      vi.mocked(getPurchase).mockResolvedValue(reviewed)

      return reviewed
    })

    expect(await screen.findByTestId('needs-review')).toHaveTextContent(/check/i)
    await userEvent.click(screen.getByRole('button', { name: 'Looks right' }))

    expect(markPurchaseReviewed).toHaveBeenCalledWith(42)
    expect(await screen.findByTestId('reviewed')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Looks right' })).not.toBeInTheDocument()
  })

  it.each(['Extracted', 'Failed', 'Reviewed', null] as const)(
    'is not offered for a purchase in %s',
    async state => {
      show(saved({ extractionState: state }))

      await screen.findByRole('heading', { name: 'Aroma' })
      expect(screen.queryByRole('button', { name: 'Looks right' })).not.toBeInTheDocument()
    },
  )
})

describe('Deleting a purchase', () => {
  it('asks first, naming the purchase and saying it cannot be undone', async () => {
    show(saved())

    await userEvent.click(await screen.findByRole('button', { name: 'Delete' }))

    const dialog = screen.getByRole('alertdialog')
    expect(dialog).toHaveTextContent('Aroma')
    expect(dialog).toHaveTextContent('19 Aug 2026')
    expect(dialog).toHaveTextContent('€3.50')
    expect(dialog).toHaveTextContent('cannot be undone')
    expect(deletePurchase).not.toHaveBeenCalled()
  })

  it('deletes on confirmation and returns to where it was opened from', async () => {
    show(saved(), '/review')
    vi.mocked(deletePurchase).mockResolvedValue(undefined)

    await userEvent.click(await screen.findByRole('button', { name: 'Delete' }))
    await userEvent.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete purchase' }),
    )

    expect(deletePurchase).toHaveBeenCalledWith(42)
    expect(await screen.findByText('Review queue')).toBeInTheDocument()
  })

  it('sends nothing when cancelled', async () => {
    show(saved())

    await userEvent.click(await screen.findByRole('button', { name: 'Delete' }))
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }))

    expect(deletePurchase).not.toHaveBeenCalled()
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Aroma' })).toBeInTheDocument()
  })

  it('reports a failed delete in the confirmation and keeps the purchase shown', async () => {
    show(saved())
    vi.mocked(deletePurchase).mockRejectedValue(new LedgerError('The ledger could not be reached.'))

    await userEvent.click(await screen.findByRole('button', { name: 'Delete' }))
    await userEvent.click(
      within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Delete purchase' }),
    )

    expect(await within(screen.getByRole('alertdialog')).findByRole('alert')).toHaveTextContent(
      'The ledger could not be reached.',
    )
    expect(screen.getByRole('heading', { name: 'Aroma' })).toBeInTheDocument()
  })
})

describe('A family member’s purchase is shown read-only', () => {
  const theirs = { recordedBy: 'ana@example.com', isMine: false }

  it('Opening a family member’s purchase', async () => {
    show(saved({ ...theirs, extractionState: 'NeedsReview' }))

    expect(await screen.findByText('Recorded by ana')).toBeInTheDocument()
    expect(screen.getAllByTestId('purchase-line')).toHaveLength(2)
    expect(screen.queryByRole('link', { name: /edit/i })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /looks right/i })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /delete/i })).not.toBeInTheDocument()
    expect(screen.queryByTestId('needs-review')).not.toBeInTheDocument()
  })

  it('names nobody on one’s own purchase', async () => {
    show(saved())

    expect(await screen.findByRole('link', { name: /edit/i })).toBeInTheDocument()
    expect(screen.queryByText(/recorded by/i)).not.toBeInTheDocument()
  })

  it('A refused change is reported in place', async () => {
    show(saved({ extractionState: 'NeedsReview' }))
    vi.mocked(markPurchaseReviewed).mockRejectedValue(
      new LedgerError('Purchase 42 was recorded by ana@example.com, and only they may change it.', {
        code: 'purchase.not_owner',
        status: 403,
      }),
    )

    await userEvent.click(await screen.findByRole('button', { name: /looks right/i }))

    expect(await screen.findByRole('alert')).toHaveTextContent('only they may change it')
    expect(screen.getByRole('heading', { name: 'Aroma' })).toBeInTheDocument()
  })
})

describe('A purchase recorded twice is marked', () => {
  it('A receipt both members had recorded', async () => {
    show(saved({ alsoRecordedBy: 'ana@example.com' }))

    expect(await screen.findByTestId('recorded-twice')).toHaveTextContent(
      /ana recorded this receipt too/i,
    )
  })
})
