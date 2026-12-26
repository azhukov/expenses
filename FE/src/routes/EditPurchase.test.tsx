import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { LedgerError } from '../api/client'
import type { CategoryView, MerchantView, PurchaseView, UnitView } from '../api/types'
import { EditPurchase } from './EditPurchase'
import { PurchaseScreen } from './PurchaseScreen'

vi.mock('../api/reads', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/reads')>()),
  getPurchase: vi.fn(),
  listMerchants: vi.fn(),
  listCategories: vi.fn(),
  listUnits: vi.fn(),
}))

vi.mock('../api/writes', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/writes')>()),
  updatePurchase: vi.fn(),
}))

const { getPurchase, listMerchants, listCategories, listUnits } = await import('../api/reads')
const { updatePurchase } = await import('../api/writes')

/**
 * Scenarios from add-purchase-review-and-edit, browser-client: "A saved purchase can be edited" ("The
 * form starts from the saved purchase", "Saving an edit", "An incomplete edit is refused", "Cancelling
 * an edit"); "A rejected edit is reported in place" ("A collision is reported", "Any other rejection").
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
  {
    id: 4,
    code: 'HOME',
    name: 'Household',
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
    amount: 2.5,
    merchantId: 7,
    merchantRaw: 'AROMA MARKET 034',
    hasReceiptImage: false,
    fiscal: null,
    expenses: [
      {
        id: 1,
        description: 'JAJA',
        quantity: 10,
        amount: 2.5,
        unitId: 1,
        unitPrice: null,
        categoryId: 3,
        categoryRaw: null,
        unitRaw: 'KOM',
        listUnitPrice: null,
        discountAmount: null,
        discountPercentage: null,
      },
    ],
    totalSaving: 0,
    savingPercentage: null,
    extractionState: 'NeedsReview',
    recordedBy: 'owner@example.com',
    isMine: true,
    alsoRecordedBy: null,
    ...overrides,
  }
}

beforeEach(() => {
  vi.mocked(getPurchase).mockResolvedValue(saved())
  vi.mocked(listMerchants).mockResolvedValue(merchants)
  vi.mocked(listCategories).mockResolvedValue(categories)
  vi.mocked(listUnits).mockResolvedValue(units)
})

afterEach(() => {
  vi.resetAllMocks()
})

function edit(purchase?: PurchaseView) {
  if (purchase) {
    vi.mocked(getPurchase).mockResolvedValue(purchase)
  }

  const router = createMemoryRouter(
    [
      { path: '/purchases/:id', element: <PurchaseScreen /> },
      { path: '/purchases/:id/edit', element: <EditPurchase /> },
    ],
    { initialEntries: ['/purchases/42', '/purchases/42/edit'], initialIndex: 1 },
  )
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })

  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )

  return router
}

describe('Editing a saved purchase', () => {
  it('starts from the saved date, amount, merchant and lines', async () => {
    edit()

    expect(await screen.findByLabelText('Merchant')).toHaveValue('AROMA MARKET 034')
    expect(screen.getByLabelText('Date')).toHaveValue('2026-08-19T14:03')
    expect(screen.getByLabelText('Total amount')).toHaveValue(2.5)

    const line = screen.getByTestId('line')
    expect(within(line).getByLabelText('Description')).toHaveValue('JAJA')
    expect(within(line).getByLabelText('Category')).toHaveValue('FOOD')
    expect(within(line).getByLabelText('Unit')).toHaveValue('PCS')
  })

  it('names no extraction engine and marks no unit as a guess', async () => {
    edit()

    await screen.findByLabelText('Merchant')
    expect(screen.queryByTestId('engine')).not.toBeInTheDocument()
    expect(screen.queryByText('Guessed from the quantity')).not.toBeInTheDocument()
  })

  it('revises the purchase on Save and shows the result on its screen', async () => {
    edit()
    vi.mocked(updatePurchase).mockImplementation(async (_, revision) => {
      const revised = saved({
        extractionState: 'Reviewed',
        expenses: [
          {
            ...saved().expenses[0],
            categoryId: revision.expenses[0].categoryCode === 'HOME' ? 4 : 3,
          },
        ],
      })
      vi.mocked(getPurchase).mockResolvedValue(revised)

      return revised
    })

    const line = await screen.findByTestId('line')
    await userEvent.selectOptions(within(line).getByLabelText('Category'), 'HOME')
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(updatePurchase).toHaveBeenCalledWith(
      42,
      expect.objectContaining({
        occurredAt: '2026-08-19T14:03',
        amount: 2.5,
        merchant: { text: 'AROMA MARKET 034', taxId: '02440261' },
        expenses: [
          expect.objectContaining({ description: 'JAJA', categoryCode: 'HOME', unitCode: 'PCS' }),
        ],
      }),
    )
    // The purchase screen first: "Household" is also an option in the form's category select, and
    // finding that one just before the form goes would assert on a detached node.
    expect(await screen.findByRole('heading', { name: 'Aroma' })).toBeInTheDocument()
    expect(
      within(await screen.findByTestId('purchase-line')).getByText('Household'),
    ).toBeInTheDocument()
  })

  it('refuses an edit with no lines and sends nothing', async () => {
    edit()

    await userEvent.click(await screen.findByRole('button', { name: 'Remove' }))
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(updatePurchase).not.toHaveBeenCalled()
    expect(screen.getByTestId('lines-error')).toHaveTextContent(
      'At least one expense line is required.',
    )
  })

  it('sends nothing on Cancel and shows the purchase as it was', async () => {
    edit()

    const description = within(await screen.findByTestId('line')).getByLabelText('Description')
    await userEvent.clear(description)
    await userEvent.type(description, 'CHANGED')
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }))

    expect(updatePurchase).not.toHaveBeenCalled()
    expect(await screen.findByRole('heading', { name: 'Aroma' })).toBeInTheDocument()
    expect(screen.getByText('JAJA')).toBeInTheDocument()
  })
})

describe('A rejected edit', () => {
  it("reports a collision in place, with the user's values kept and a way to the other purchase", async () => {
    edit()
    vi.mocked(updatePurchase).mockRejectedValue(
      new LedgerError(
        'Purchase 7 already occurred at 2026-08-19 14:03 for 2.50. Nothing was changed.',
        {
          code: 'purchase.occurrence_conflict',
          status: 409,
          fields: { conflictingPurchaseId: 7 },
        },
      ),
    )

    const description = within(await screen.findByTestId('line')).getByLabelText('Description')
    await userEvent.clear(description)
    await userEvent.type(description, 'EGGS')
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'A purchase with this date, time and amount already exists.',
    )
    expect(screen.getByRole('link', { name: 'Open that purchase' })).toHaveAttribute(
      'href',
      '/purchases/7',
    )
    expect(description).toHaveValue('EGGS')
  })

  it("reports any other rejection in the ledger's words, keeping the user's values", async () => {
    edit()
    vi.mocked(updatePurchase).mockRejectedValue(
      new LedgerError('The purchase amount is 2.50 while its expenses sum to 3.00.', {
        code: 'purchase.reconciliation_mismatch',
        status: 400,
      }),
    )

    const amount = within(await screen.findByTestId('line')).getByLabelText('Amount')
    await userEvent.clear(amount)
    await userEvent.type(amount, '3')
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'The purchase amount is 2.50 while its expenses sum to 3.00.',
    )
    expect(amount).toHaveValue(3)
  })
})

describe('An edit that may repeat a family member’s purchase', () => {
  async function asked() {
    edit()
    vi.mocked(updatePurchase).mockRejectedValueOnce(
      new LedgerError('This may be a purchase already recorded.', {
        code: 'purchase.possible_duplicate',
        status: 409,
        fields: {
          purchaseId: 7,
          occurredAt: '2026-08-19T14:03:00',
          amount: 2.5,
          recordedBy: 'ana@example.com',
          isMine: false,
        },
      }),
    )

    const description = within(await screen.findByTestId('line')).getByLabelText('Description')
    await userEvent.clear(description)
    await userEvent.type(description, 'EGGS')
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))

    return await screen.findByRole('group', { name: /same purchase/i })
  }

  it('The same purchase while editing', async () => {
    const question = await asked()

    await userEvent.click(within(question).getByRole('button', { name: /the same/i }))

    expect(updatePurchase).toHaveBeenCalledTimes(1)
    expect(screen.queryByRole('group', { name: /same purchase/i })).not.toBeInTheDocument()
    expect(within(screen.getByTestId('line')).getByLabelText('Description')).toHaveValue('EGGS')
  })

  it('sends the values as they now stand when it is a different purchase', async () => {
    const question = await asked()
    vi.mocked(updatePurchase).mockResolvedValue(saved())
    await userEvent.type(screen.getByLabelText('Merchant'), '!')

    await userEvent.click(within(question).getByRole('button', { name: /different/i }))

    await waitFor(() => expect(updatePurchase).toHaveBeenCalledTimes(2))
    const [, revision] = vi.mocked(updatePurchase).mock.calls[1]
    expect(revision.notDuplicateOf).toEqual([7])
    expect(revision.expenses[0].description).toBe('EGGS')
    expect(revision.merchant?.text).toBe('AROMA MARKET 034!')
  })
})

describe('A family member’s purchase cannot be edited by its address', () => {
  it('shows the purchase instead of the form', async () => {
    edit(saved({ recordedBy: 'ana@example.com', isMine: false }))

    expect(await screen.findByText('Recorded by ana')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument()
  })
})
