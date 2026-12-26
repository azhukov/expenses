import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import type { MerchantView, PurchaseView } from '../api/types'
import { PurchaseScreen } from './PurchaseScreen'
import { ReviewQueue } from './ReviewQueue'

vi.mock('../api/reads', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/reads')>()),
  getPurchase: vi.fn(),
  listPurchasesNeedingReview: vi.fn(),
  listMerchants: vi.fn(),
  listCategories: vi.fn(),
  listUnits: vi.fn(),
}))

vi.mock('../api/writes', async importOriginal => ({
  ...(await importOriginal<typeof import('../api/writes')>()),
  markPurchaseReviewed: vi.fn(),
}))

const { getPurchase, listPurchasesNeedingReview, listMerchants, listCategories, listUnits } =
  await import('../api/reads')
const { markPurchaseReviewed } = await import('../api/writes')

/**
 * Scenarios from add-purchase-review-and-edit, browser-client: "The review queue lists every purchase
 * needing review" ("Purchases from several months", "A reviewed purchase leaves the queue", "An empty
 * queue").
 */
const merchants: MerchantView[] = [
  { id: 7, name: 'Aroma', taxId: null, parentId: null, parentName: null, isActive: true },
]

function needing(
  id: number,
  occurredAt: string,
  overrides: Partial<PurchaseView> = {},
): PurchaseView {
  return {
    id,
    occurredAt,
    amount: id,
    merchantId: 7,
    merchantRaw: null,
    hasReceiptImage: false,
    fiscal: null,
    expenses: [],
    totalSaving: 0,
    savingPercentage: null,
    extractionState: 'NeedsReview',
    recordedBy: 'owner@example.com',
    isMine: true,
    alsoRecordedBy: null,
    ...overrides,
  }
}

const queue = [
  needing(3, '2026-12-10T09:00:00', { merchantRaw: 'THIRD', merchantId: null }),
  needing(2, '2026-12-02T09:00:00', { merchantRaw: 'SECOND', merchantId: null }),
  needing(1, '2026-11-20T09:00:00', { merchantRaw: 'FIRST', merchantId: null }),
]

beforeEach(() => {
  vi.mocked(listMerchants).mockResolvedValue(merchants)
  vi.mocked(listCategories).mockResolvedValue([])
  vi.mocked(listUnits).mockResolvedValue([])
})

afterEach(() => {
  vi.resetAllMocks()
})

function openQueue() {
  const router = createMemoryRouter(
    [
      { path: '/', element: <p>Home screen</p> },
      { path: '/review', element: <ReviewQueue /> },
      { path: '/purchases/:id', element: <PurchaseScreen /> },
    ],
    { initialEntries: ['/', '/review'], initialIndex: 1 },
  )
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })

  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )
}

describe('The review queue', () => {
  it('lists every purchase needing review from several months, most recent first', async () => {
    vi.mocked(listPurchasesNeedingReview).mockResolvedValue(queue)

    openQueue()

    const links = await screen.findAllByRole('link', { name: /THIRD|SECOND|FIRST/ })
    expect(links.map(link => link.textContent)).toEqual([
      expect.stringContaining('THIRD'),
      expect.stringContaining('SECOND'),
      expect.stringContaining('FIRST'),
    ])
    expect(screen.getAllByRole('heading', { level: 2 }).length).toBeGreaterThanOrEqual(3)
  })

  it('opens a purchase from an entry, and loses it once it is accepted', async () => {
    vi.mocked(listPurchasesNeedingReview).mockResolvedValue(queue)
    vi.mocked(getPurchase).mockResolvedValue(queue[1])
    vi.mocked(markPurchaseReviewed).mockImplementation(async () => {
      const reviewed = { ...queue[1], extractionState: 'Reviewed' as const }
      vi.mocked(getPurchase).mockResolvedValue(reviewed)
      vi.mocked(listPurchasesNeedingReview).mockResolvedValue([queue[0], queue[2]])

      return reviewed
    })

    openQueue()
    await userEvent.click(await screen.findByRole('link', { name: /SECOND/ }))
    await userEvent.click(await screen.findByRole('button', { name: 'Looks right' }))
    await screen.findByTestId('reviewed')
    await userEvent.click(screen.getByRole('button', { name: /back/i }))

    await screen.findByRole('link', { name: /THIRD/ })
    expect(screen.queryByRole('link', { name: /SECOND/ })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: /FIRST/ })).toBeInTheDocument()
  })

  it('says when nothing needs review, with a way home', async () => {
    vi.mocked(listPurchasesNeedingReview).mockResolvedValue([])

    openQueue()

    expect(await screen.findByText('Nothing needs review.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('link', { name: /home/i }))
    expect(await screen.findByText('Home screen')).toBeInTheDocument()
  })

  it('reports a queue it could not read, with a retry', async () => {
    vi.mocked(listPurchasesNeedingReview).mockRejectedValue(new Error('offline'))

    openQueue()

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    vi.mocked(listPurchasesNeedingReview).mockResolvedValue(queue)
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByRole('link', { name: /THIRD/ })).toBeInTheDocument()
    expect(within(screen.getByRole('main')).queryByRole('alert')).not.toBeInTheDocument()
  })
})
