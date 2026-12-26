import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { LedgerError } from './client'
import {
  countPurchases,
  exportPurchases,
  getPurchase,
  getReceiptImage,
  listCategories,
  listFamilies,
  listMerchants,
  listPurchases,
  listPurchasesNeedingReview,
  listUnits,
  listUsers,
} from './reads'

const fetchMock = vi.fn()

beforeEach(() => {
  vi.stubGlobal('fetch', fetchMock)
  fetchMock.mockResolvedValue({ ok: true, status: 200, json: async () => [] })
})

afterEach(() => {
  fetchMock.mockReset()
  vi.unstubAllGlobals()
})

function requestedPath() {
  return fetchMock.mock.calls[0][0] as string
}

describe('The read functions address the API', () => {
  it('asks for purchases within an occurrence range', async () => {
    await listPurchases({ from: '2026-09-01', to: '2026-09-30' })

    expect(requestedPath()).toBe(
      'http://ledger.test:9000/purchases?from=2026-09-01&to=2026-09-30&skip=0&take=200',
    )
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it("asks for the family's purchases as well only where told to", async () => {
    await listPurchases({ from: '2026-09-01', to: '2026-09-30' }, 'family')

    expect(requestedPath()).toBe(
      'http://ledger.test:9000/purchases?from=2026-09-01&to=2026-09-30&skip=0&take=200&scope=family',
    )
  })

  it('asks for every family', async () => {
    await expect(listFamilies()).resolves.toEqual([])

    expect(requestedPath()).toBe('http://ledger.test:9000/families')
  })

  it('reads every page of a range, not only the first', async () => {
    const page = (first: number, count: number) =>
      Array.from({ length: count }, (_, index) => ({ id: first + index }))
    fetchMock
      .mockResolvedValueOnce({ ok: true, status: 200, json: async () => page(1, 200) })
      .mockResolvedValueOnce({ ok: true, status: 200, json: async () => page(201, 200) })
      .mockResolvedValueOnce({ ok: true, status: 200, json: async () => page(401, 3) })

    const purchases = await listPurchases({ from: '2026-09-01', to: '2026-09-30' })

    expect(purchases).toHaveLength(403)
    expect(fetchMock.mock.calls.map(call => call[0] as string)).toEqual([
      'http://ledger.test:9000/purchases?from=2026-09-01&to=2026-09-30&skip=0&take=200',
      'http://ledger.test:9000/purchases?from=2026-09-01&to=2026-09-30&skip=200&take=200',
      'http://ledger.test:9000/purchases?from=2026-09-01&to=2026-09-30&skip=400&take=200',
    ])
  })

  it('keeps a purchase once when a page boundary shifts between reads', async () => {
    const page = (first: number, count: number) =>
      Array.from({ length: count }, (_, index) => ({ id: first + index }))
    fetchMock
      .mockResolvedValueOnce({ ok: true, status: 200, json: async () => page(1, 200) })
      // A purchase recorded meanwhile pushes id 200 onto the second page.
      .mockResolvedValueOnce({ ok: true, status: 200, json: async () => page(200, 5) })

    const purchases = await listPurchases({ from: '2026-09-01', to: '2026-09-30' })

    expect(purchases.map(purchase => purchase.id)).toEqual(page(1, 204).map(p => p.id))
  })

  it('asks for the merchant dictionary', async () => {
    await listMerchants()

    expect(requestedPath()).toBe('http://ledger.test:9000/merchants')
  })

  it('asks for the category dictionary', async () => {
    await listCategories()

    expect(requestedPath()).toBe('http://ledger.test:9000/categories')
  })

  it('asks for the unit dictionary', async () => {
    await expect(listUnits()).resolves.toEqual([])

    expect(requestedPath()).toBe('http://ledger.test:9000/units')
  })

  it('asks for one purchase by its identifier', async () => {
    fetchMock.mockResolvedValue({ ok: true, status: 200, json: async () => ({ id: 42 }) })

    await expect(getPurchase(42)).resolves.toEqual({ id: 42 })

    expect(requestedPath()).toBe('http://ledger.test:9000/purchases/42')
  })

  it('asks for every purchase needing review, whenever it occurred, in one page', async () => {
    await listPurchasesNeedingReview()

    expect(requestedPath()).toBe('http://ledger.test:9000/purchases?state=NeedsReview&take=200')
  })

  it('asks how many purchases the ledger holds, across every date', async () => {
    fetchMock.mockResolvedValue({ ok: true, status: 200, json: async () => ({ count: 12 }) })

    await expect(countPurchases()).resolves.toBe(12)

    expect(requestedPath()).toBe('http://ledger.test:9000/purchases/count')
  })
})

describe('The export addresses the API', () => {
  const csv = new Blob(['purchase_id'], { type: 'text/csv' })

  beforeEach(() => {
    fetchMock.mockResolvedValue({ ok: true, status: 200, blob: async () => csv })
  })

  it('asks for everything when given no range, as CSV', async () => {
    await expect(exportPurchases()).resolves.toBe(csv)

    expect(requestedPath()).toBe('http://ledger.test:9000/purchases/export')
    expect(fetchMock.mock.calls[0][1]).toMatchObject({ headers: { accept: 'text/csv' } })
  })

  it("asks for the family's, with a range and without", async () => {
    await exportPurchases({ from: '2026-10-05', to: '2026-10-12' }, 'family')
    await exportPurchases(undefined, 'family')

    expect(fetchMock.mock.calls.map(call => call[0] as string)).toEqual([
      'http://ledger.test:9000/purchases/export?from=2026-10-05&to=2026-10-12&scope=family',
      'http://ledger.test:9000/purchases/export?scope=family',
    ])
  })

  it('asks for an inclusive range', async () => {
    await exportPurchases({ from: '2026-10-05', to: '2026-10-12' })

    expect(requestedPath()).toBe(
      'http://ledger.test:9000/purchases/export?from=2026-10-05&to=2026-10-12',
    )
  })
})

describe('The receipt image is loaded with the token', () => {
  it("reads a purchase's receipt image as a file from the ledger", async () => {
    const image = new Blob(['jpeg'], { type: 'image/jpeg' })
    fetchMock.mockResolvedValue({ ok: true, status: 200, blob: async () => image })

    await expect(getReceiptImage(42)).resolves.toBe(image)
    expect(requestedPath()).toBe('http://ledger.test:9000/purchases/42/receipt/content')
  })
})

describe('Listing the users', () => {
  const users = [
    { id: 1, email: 'owner@example.com', isAdmin: true, hasMcpKey: false, family: null },
  ]

  it('asks for every user', async () => {
    fetchMock.mockResolvedValue({ ok: true, status: 200, json: async () => users })

    await expect(listUsers()).resolves.toEqual(users)

    expect(requestedPath()).toBe('http://ledger.test:9000/users')
  })

  it("surfaces the ledger's own refusal", async () => {
    fetchMock.mockResolvedValue({
      ok: false,
      status: 403,
      json: async () => ({
        code: 'auth.not_administrator',
        message: 'Only an administrator may manage users.',
        fields: {},
      }),
    })

    const failure = (await listUsers().catch((error: unknown) => error)) as LedgerError

    expect(failure).toBeInstanceOf(LedgerError)
    expect(failure.code).toBe('auth.not_administrator')
    expect(failure.message).toBe('Only an administrator may manage users.')
  })
})
