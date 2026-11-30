import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { queryKeys } from '../api/queries'
import type { CaptureResult, CategoryView, UnitView } from '../api/types'

import { Capture } from './Capture'
import { CaptureReview } from './CaptureReview'

/**
 * The reads are mocked rather than the hooks. A mocked hook has its data on the first render, which
 * is the one thing these scenarios are about not being able to count on.
 */
vi.mock('../api/reads', async importActual => ({
  ...(await importActual<typeof import('../api/reads')>()),
  listCategories: vi.fn(),
  listUnits: vi.fn(),
}))

vi.mock('../api/writes', () => ({
  captureReceipt: vi.fn(),
  captureFiscal: vi.fn(),
  recordPurchase: vi.fn(),
}))

/** No live camera, so the photograph control is the whole capture screen. */
vi.mock('../capture/scanner', () => ({ startScanning: () => Promise.resolve(null) }))

const reads = await import('../api/reads')
const { captureReceipt } = await import('../api/writes')
const capture = vi.mocked(captureReceipt)
const listCategories = vi.mocked(reads.listCategories)
const listUnits = vi.mocked(reads.listUnits)

const units: UnitView[] = [
  { id: 4, code: 'KG', name: 'Kilogram', symbol: 'kg', kind: 'Mass', isActive: true, aliases: [] },
  { id: 1, code: 'PCS', name: 'Piece', symbol: 'pcs', kind: 'Count', isActive: true, aliases: [] },
]

const categories: CategoryView[] = [
  {
    id: 3,
    code: 'BAKERY',
    name: 'Bakery',
    parentId: null,
    parentCode: null,
    isSystem: true,
    isActive: true,
  },
]

const noFiscal = { ikof: null, jikr: null, issuerTaxNumber: null, createdAt: null, total: null }

function captured(): CaptureResult {
  return {
    tempKey: '0f2b0a3c-0000-4000-8000-000000000001',
    state: 'Extracted',
    failureReason: null,
    result: {
      engineName: 'vision-gpt',
      engineVersion: '1',
      stepsRun: ['vision'],
      candidates: [
        {
          lineNumber: 1,
          description: 'Bread',
          amount: 2.5,
          quantity: 1,
          unitPrice: 2.5,
          listUnitPrice: null,
          discountAmount: null,
          taxRatePercent: null,
          categoryRaw: null,
          unitRaw: 'KOM',
          categoryId: 3,
          unitId: 1,
          provenance: {},
          reportedConfidence: {},
          unitInferred: false,
        },
      ],
      total: 2.5,
      taxRatePercent: null,
      taxAmount: null,
      merchantName: 'Mercadona',
      merchantTaxId: null,
      provenance: {},
      reportedConfidence: {},
    },
    validation: { checks: [] },
    supplied: noFiscal,
    extracted: { ...noFiscal, createdAt: '2026-09-01T10:15:00' },
    fiscalSource: 'DecodedFromCode',
    fiscalPayload: null,
    alreadyRecorded: null,
  } as unknown as CaptureResult
}

/** A read the test settles by hand. */
function deferred<T>() {
  let resolve!: (value: T) => void
  const promise = new Promise<T>(settle => {
    resolve = settle
  })

  return { promise, resolve }
}

function newClient() {
  return new QueryClient({ defaultOptions: { queries: { retry: false } } })
}

function show(client = newClient()) {
  render(
    <QueryClientProvider client={client}>
      <CaptureReview capture={captured()} onConfirm={vi.fn()} failure={null} isConfirming={false} />
    </QueryClientProvider>,
  )

  return client
}

/** The capture screen itself, for what happens before and around the review. */
function showCapture() {
  const router = createMemoryRouter([{ path: '/capture', element: <Capture /> }], {
    initialEntries: ['/capture'],
  })

  render(
    <QueryClientProvider client={newClient()}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )
}

function unit() {
  return within(screen.getByTestId('line')).getByLabelText('Unit')
}

function category() {
  return within(screen.getByTestId('line')).getByLabelText('Category')
}

beforeEach(() => {
  listCategories.mockReset()
  listUnits.mockReset()
  capture.mockReset()
  listCategories.mockResolvedValue(categories)
  listUnits.mockResolvedValue(units)
})

describe('Review waits for units and categories', () => {
  it('shows no lines until the units arrive, then the unit the line carries', async () => {
    const late = deferred<UnitView[]>()
    listUnits.mockReturnValue(late.promise)

    show()

    expect(await screen.findByRole('status')).toHaveTextContent(/preparing the review/i)
    expect(screen.queryByTestId('line')).not.toBeInTheDocument()

    await act(async () => late.resolve(units))

    expect(await screen.findByTestId('line')).toBeInTheDocument()
    expect(unit()).toHaveValue('PCS')
  })

  it('shows no lines until the categories arrive, then the category the line carries', async () => {
    const late = deferred<CategoryView[]>()
    listCategories.mockReturnValue(late.promise)

    show()

    // Long enough for the units, which are not held back, to have arrived.
    await waitFor(() => expect(listUnits).toHaveBeenCalled())
    await act(async () => Promise.resolve())
    expect(screen.queryByTestId('line')).not.toBeInTheDocument()

    await act(async () => late.resolve(categories))

    expect(await screen.findByTestId('line')).toBeInTheDocument()
    expect(category()).toHaveValue('BAKERY')
  })

  it('presents the lines at once where both are already read', () => {
    const client = newClient()
    client.setQueryData(queryKeys.units, units)
    client.setQueryData(queryKeys.categories, categories)

    show(client)

    expect(unit()).toHaveValue('PCS')
    expect(category()).toHaveValue('BAKERY')
  })

  it('keeps an edit when the units are read again', async () => {
    const client = newClient()
    client.setQueryData(queryKeys.units, units)
    client.setQueryData(queryKeys.categories, categories)
    show(client)

    await userEvent.selectOptions(unit(), 'KG')
    await act(() => client.invalidateQueries({ queryKey: queryKeys.units }))

    expect(listUnits).toHaveBeenCalled()
    expect(unit()).toHaveValue('KG')
  })
})

describe('Reading starts before the capture', () => {
  it('requests the units and categories when the capture screen opens', async () => {
    showCapture()

    expect(await screen.findByLabelText(/photograph the receipt/i)).toBeInTheDocument()
    expect(listUnits).toHaveBeenCalledTimes(1)
    expect(listCategories).toHaveBeenCalledTimes(1)
    expect(capture).not.toHaveBeenCalled()
  })
})

describe('A reference data failure at review can be retried', () => {
  it('reports that the units could not be loaded, and shows no lines', async () => {
    listUnits.mockRejectedValue(new Error('down'))

    show()

    expect(await screen.findByRole('alert')).toHaveTextContent(
      /units and categories could not be loaded/i,
    )
    expect(screen.getByRole('button', { name: /try again/i })).toBeInTheDocument()
    expect(screen.queryByTestId('line')).not.toBeInTheDocument()
  })

  it('reports that the categories could not be loaded', async () => {
    listCategories.mockRejectedValue(new Error('down'))

    show()

    expect(await screen.findByRole('alert')).toHaveTextContent(
      /units and categories could not be loaded/i,
    )
    expect(screen.getByRole('button', { name: /try again/i })).toBeInTheDocument()
  })

  it('presents the same capture once trying again succeeds, re-reading only what failed', async () => {
    listUnits.mockRejectedValueOnce(new Error('down'))

    show()

    await userEvent.click(await screen.findByRole('button', { name: /try again/i }))

    expect(await screen.findByTestId('line')).toBeInTheDocument()
    expect(unit()).toHaveValue('PCS')
    expect(screen.getByLabelText(/merchant/i)).toHaveValue('Mercadona')
    expect(listUnits).toHaveBeenCalledTimes(2)
    expect(listCategories).toHaveBeenCalledTimes(1)
  })

  it('does not capture the receipt again', async () => {
    capture.mockResolvedValue(captured())
    listUnits.mockRejectedValue(new Error('down'))
    showCapture()

    const image = new File(['bytes'], 'receipt.jpg', { type: 'image/jpeg' })
    await userEvent.upload(await screen.findByLabelText(/photograph the receipt/i), image)
    const again = await screen.findByRole('button', { name: /try again/i })

    listUnits.mockResolvedValue(units)
    await userEvent.click(again)

    expect(await screen.findByTestId('line')).toBeInTheDocument()
    expect(unit()).toHaveValue('PCS')
    expect(capture).toHaveBeenCalledTimes(1)
  })

  it('keeps presenting the review when a refresh fails', async () => {
    const client = newClient()
    client.setQueryData(queryKeys.units, units)
    client.setQueryData(queryKeys.categories, categories)
    show(client)

    listUnits.mockRejectedValue(new Error('down'))
    listCategories.mockRejectedValue(new Error('down'))
    await act(() => client.invalidateQueries())

    expect(client.getQueryState(queryKeys.units)?.status).toBe('error')
    expect(unit()).toHaveValue('PCS')
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})
