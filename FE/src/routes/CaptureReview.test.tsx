import { fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { describe, expect, it, vi } from 'vitest'

import type { AlreadyRecordedInvoice, CaptureResult } from '../api/types'
import { describeWhen } from '../format/format'

import { CaptureReview } from './CaptureReview'

vi.mock('../api/queries', async importActual => ({
  ...(await importActual<typeof import('../api/queries')>()),
  useCategories: () => ({ data: [{ id: 3, code: 'groceries', name: 'Groceries' }] }),
  useUnits: () => ({
    data: [
      { id: 5, code: 'kg', name: 'Kilogram', symbol: 'kg' },
      { id: 1, code: 'PCS', name: 'Piece', symbol: 'pcs' },
      { id: 4, code: 'KG', name: 'Kilo', symbol: 'kg' },
    ],
  }),
}))

const noFiscal = { ikof: null, jikr: null, issuerTaxNumber: null, createdAt: null, total: null }

function candidate(overrides: Record<string, unknown> = {}) {
  return {
    lineNumber: 1,
    description: 'Bread',
    amount: 2.5,
    quantity: 1,
    unitPrice: 2.5,
    listUnitPrice: null,
    discountAmount: null,
    taxRatePercent: null,
    categoryRaw: null,
    unitRaw: null,
    categoryId: 3,
    unitId: 5,
    provenance: {},
    reportedConfidence: {},
    unitInferred: false,
    ...overrides,
  }
}

function captured(overrides: Record<string, unknown> = {}): CaptureResult {
  return {
    tempKey: '0f2b0a3c-0000-4000-8000-000000000001',
    state: 'Extracted',
    failureReason: null,
    result: {
      engineName: 'vision-gpt',
      engineVersion: '1',
      stepsRun: ['vision'],
      candidates: [candidate()],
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
    ...overrides,
  }
}

/** The purchase that carries the capture's invoice already, recorded by another family member. */
const earlier: AlreadyRecordedInvoice = {
  purchaseId: 41,
  occurredAt: '2026-08-29T14:59:22',
  amount: 8.48,
  recordedBy: 'ana@example.com',
  isMine: false,
  preventsConfirmation: true,
}

function show(capture: CaptureResult = captured()) {
  const onConfirm = vi.fn()

  render(
    <MemoryRouter>
      <CaptureReview capture={capture} onConfirm={onConfirm} failure={null} isConfirming={false} />
    </MemoryRouter>,
  )

  return { onConfirm, confirm: screen.getByRole('button', { name: /confirm/i }) }
}

function line() {
  return screen.getAllByTestId('line')[0]
}

describe('The review screen refuses an incomplete purchase', () => {
  it('does not submit, and marks the input, when a line amount is blank', async () => {
    const { onConfirm, confirm } = show()

    await userEvent.clear(within(line()).getByLabelText(/amount/i))
    await userEvent.click(confirm)

    expect(onConfirm).not.toHaveBeenCalled()
    expect(within(line()).getByLabelText(/amount/i)).toHaveAttribute('aria-invalid', 'true')
    expect(within(line()).getByText(/amount is required/i)).toBeInTheDocument()
  })

  it('leaves the valid inputs unmarked', async () => {
    const { confirm } = show()

    await userEvent.clear(within(line()).getByLabelText(/amount/i))
    await userEvent.click(confirm)

    expect(within(line()).getByLabelText(/description/i)).not.toHaveAttribute(
      'aria-invalid',
      'true',
    )
    expect(screen.getByLabelText(/merchant/i)).not.toHaveAttribute('aria-invalid', 'true')
  })

  it('marks nothing before the first attempt to confirm', () => {
    show(captured({ result: null, state: 'Failed', failureReason: 'The image could not be read.' }))

    expect(screen.queryByRole('alert', { name: /required/i })).not.toBeInTheDocument()
    expect(screen.getByLabelText(/total amount/i)).not.toHaveAttribute('aria-invalid', 'true')
  })

  it('reports every required value when nothing is filled in', async () => {
    // A failed capture that decoded no fiscal code either, which is the one that leaves every
    // field empty: a date the receipt established would satisfy the rule by itself.
    const { onConfirm, confirm } = show(
      captured({
        result: null,
        state: 'Failed',
        failureReason: 'The image could not be read.',
        extracted: noFiscal,
      }),
    )

    await userEvent.click(confirm)

    expect(onConfirm).not.toHaveBeenCalled()
    expect(screen.getByLabelText(/total amount/i)).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByLabelText(/^date/i)).toHaveAttribute('aria-invalid', 'true')
    expect(within(line()).getByLabelText(/description/i)).toHaveAttribute('aria-invalid', 'true')
    expect(within(line()).getByLabelText(/unit/i)).toHaveAttribute('aria-invalid', 'true')
  })

  it('does not submit a purchase with no lines', async () => {
    const { onConfirm, confirm } = show()

    await userEvent.click(screen.getByRole('button', { name: /remove/i }))
    await userEvent.click(confirm)

    expect(onConfirm).not.toHaveBeenCalled()
    expect(screen.getByText(/at least one expense line/i)).toBeInTheDocument()
  })

  it('does not submit a description longer than 200 characters', async () => {
    const { onConfirm, confirm } = show()

    const description = within(line()).getByLabelText(/description/i)

    // Typed in one go rather than keystroke by keystroke: 201 characters is what is under test,
    // not the typing.
    fireEvent.change(description, { target: { value: 'x'.repeat(201) } })
    await userEvent.click(confirm)

    expect(onConfirm).not.toHaveBeenCalled()
    expect(description).toHaveAttribute('aria-invalid', 'true')
  })

  it('submits when the optional values are the only ones left empty', async () => {
    const { onConfirm, confirm } = show()

    await userEvent.clear(screen.getByLabelText(/merchant/i))
    await userEvent.selectOptions(within(line()).getByLabelText(/category/i), '')
    await userEvent.click(confirm)

    expect(onConfirm).toHaveBeenCalledTimes(1)
  })
})

describe('A missing date never reaches the ledger', () => {
  it('marks the date rather than submitting it', async () => {
    const { onConfirm, confirm } = show(captured({ extracted: noFiscal, supplied: noFiscal }))

    await userEvent.click(confirm)

    expect(onConfirm).not.toHaveBeenCalled()
    expect(screen.getByLabelText(/^date/i)).toHaveAttribute('aria-invalid', 'true')
    expect(within(line()).getByLabelText(/description/i)).toHaveValue('Bread')
  })
})

describe('Values a poor photograph left unread arrive empty', () => {
  it('shows an unread description and amount as empty inputs, and asks for them', async () => {
    const base = captured()
    const { onConfirm, confirm } = show({
      ...base,
      result: {
        ...base.result!,
        candidates: [candidate({ description: null, amount: null })],
      },
    })

    expect(within(line()).getByLabelText(/description/i)).toHaveValue('')
    // A number input reports an empty value as null.
    expect(within(line()).getByLabelText(/amount/i)).toHaveValue(null)

    await userEvent.click(confirm)

    expect(onConfirm).not.toHaveBeenCalled()
    expect(within(line()).getByLabelText(/amount/i)).toHaveAttribute('aria-invalid', 'true')
  })
})

describe('A date read off the image prefills review', () => {
  it('fills the date from the reading and confirms with it', async () => {
    const base = captured({ extracted: noFiscal, supplied: noFiscal })
    const { onConfirm, confirm } = show({
      ...base,
      result: { ...base.result!, occurredAt: '2026-08-24T12:50:08' },
    })

    expect(screen.getByLabelText(/^date/i)).toHaveValue('2026-08-24T12:50')

    await userEvent.click(confirm)

    expect(onConfirm).toHaveBeenCalledWith(
      expect.objectContaining({ occurredAt: '2026-08-24T12:50' }),
    )
  })

  it('prefers the fiscal date over the reading', () => {
    const base = captured()
    show({ ...base, result: { ...base.result!, occurredAt: '2026-08-24T12:50:08' } })

    expect(screen.getByLabelText(/^date/i)).toHaveValue('2026-09-01T10:15')
  })
})

describe('Invalid values are marked on the inputs at fault', () => {
  it('clears a mark as soon as the value becomes valid, without confirming again', async () => {
    const { confirm } = show()

    const amount = within(line()).getByLabelText(/amount/i)
    await userEvent.clear(amount)
    await userEvent.click(confirm)
    expect(amount).toHaveAttribute('aria-invalid', 'true')

    await userEvent.type(amount, '2.5')

    expect(amount).not.toHaveAttribute('aria-invalid', 'true')
    expect(within(line()).queryByText(/amount is required/i)).not.toBeInTheDocument()
  })

  /**
   * The message is described by the input, not part of its name. When it lived inside the wrapping
   * label the field's accessible name became "Amount An amount is required.", which is both wrong
   * to hear and enough to lose the field to any exact query.
   */
  it('does not make the message part of the input name', async () => {
    const { confirm } = show()

    await userEvent.clear(within(line()).getByLabelText('Amount', { exact: true }))
    await userEvent.click(confirm)

    expect(within(line()).getByLabelText('Amount', { exact: true })).toHaveAttribute(
      'aria-invalid',
      'true',
    )
  })

  it('associates the message with the input it is about', async () => {
    const { confirm } = show()

    const amount = within(line()).getByLabelText(/amount/i)
    await userEvent.clear(amount)
    await userEvent.click(confirm)

    const described = amount.getAttribute('aria-describedby')
    expect(described).toBeTruthy()
    expect(document.getElementById(described!)).toHaveTextContent(/amount is required/i)
  })
})

describe('The review screen names the extraction engine', () => {
  it('names the engine the capture response reported', () => {
    show()

    expect(screen.getByTestId('engine')).toHaveTextContent('vision-gpt')
  })

  it('states that there is no reading where extraction produced none', () => {
    show(captured({ result: null, state: 'Failed', failureReason: 'The image could not be read.' }))

    expect(screen.getByTestId('engine')).toHaveTextContent(/no extraction engine reading/i)
    expect(screen.queryByText('vision-gpt')).not.toBeInTheDocument()
  })
})

describe('The review screen shows how the lines stand against the total', () => {
  it('says the lines add up when they match the total', () => {
    show()

    expect(screen.getByTestId('line-balance')).toHaveTextContent('Lines €2.50 of €2.50')
    expect(screen.getByTestId('line-balance')).toHaveTextContent('Adds up')
  })

  it('says how much is left as a line amount is changed, and still confirms', async () => {
    const { onConfirm, confirm } = show()

    const amount = within(line()).getByLabelText('Amount', { exact: true })
    await userEvent.clear(amount)
    await userEvent.type(amount, '2.2')

    expect(screen.getByTestId('line-balance')).toHaveTextContent('Lines €2.20 of €2.50')
    expect(screen.getByTestId('line-balance')).toHaveTextContent('€0.30 left')

    // Information, not a rule: the ledger is what refuses a purchase that does not add up.
    await userEvent.click(confirm)
    expect(onConfirm).toHaveBeenCalledOnce()
  })

  it('says by how much the lines exceed the total', async () => {
    show()

    const amount = within(line()).getByLabelText('Amount', { exact: true })
    await userEvent.clear(amount)
    await userEvent.type(amount, '3')

    expect(screen.getByTestId('line-balance')).toHaveTextContent('€0.50 over')
  })

  it('Decimal amounts add up exactly: 0.10 and 0.20 against 0.30', async () => {
    show()

    const total = screen.getByLabelText(/total amount/i)
    await userEvent.clear(total)
    await userEvent.type(total, '0.3')

    const amount = within(line()).getByLabelText('Amount', { exact: true })
    await userEvent.clear(amount)
    await userEvent.type(amount, '0.1')

    await userEvent.click(screen.getByRole('button', { name: /add a line/i }))
    const added = screen.getAllByTestId('line')[1]
    await userEvent.type(within(added).getByLabelText('Amount', { exact: true }), '0.2')

    expect(screen.getByTestId('line-balance')).toHaveTextContent('Lines €0.30 of €0.30')
    expect(screen.getByTestId('line-balance')).toHaveTextContent('Adds up')
  })

  it('shows no balance while the total is blank', async () => {
    show()

    await userEvent.clear(screen.getByLabelText(/total amount/i))

    expect(screen.queryByTestId('line-balance')).not.toBeInTheDocument()
  })
})

describe('An invoice already recorded is flagged at review', () => {
  it('states that the invoice appears to be recorded already, with that purchase date, and still confirms', async () => {
    const occurredAt = '2026-08-29T14:59:22'
    const { onConfirm, confirm } = show(
      captured({ alreadyRecorded: { ...earlier, occurredAt, preventsConfirmation: false } }),
    )

    const warning = screen.getByTestId('already-recorded')
    expect(warning).toHaveTextContent(/recorded already/i)
    expect(warning).toHaveTextContent(describeWhen(occurredAt))

    await userEvent.click(confirm)

    expect(onConfirm).toHaveBeenCalled()
  })

  it('A duplicate is blocked', async () => {
    const { onConfirm, confirm } = show(captured({ alreadyRecorded: earlier }))

    const blocked = screen.getByTestId('already-recorded')
    expect(blocked).toHaveTextContent(/ana already recorded this receipt/i)
    expect(blocked).toHaveTextContent('29 Aug 2026')
    expect(blocked).toHaveTextContent('€8.48')
    expect(within(blocked).getByRole('link', { name: /open that purchase/i })).toHaveAttribute(
      'href',
      '/purchases/41',
    )
    expect(confirm).toBeDisabled()

    // Enter in a field submits a form whose button is disabled in some browsers; nothing may go.
    fireEvent.submit(confirm.closest('form') as HTMLFormElement)
    expect(onConfirm).not.toHaveBeenCalled()
  })

  it('says so where the earlier purchase is the reader’s own', () => {
    show(
      captured({
        alreadyRecorded: { ...earlier, recordedBy: 'owner@example.com', isMine: true },
      }),
    )

    expect(screen.getByTestId('already-recorded')).toHaveTextContent(
      /you already recorded this receipt/i,
    )
  })

  it('shows no duplicate warning when the response names no earlier purchase', () => {
    show()

    expect(screen.queryByTestId('already-recorded')).not.toBeInTheDocument()
  })
})

describe('Values the review screen does not show are warned about, never refused', () => {
  it('warns about a unit price and a half discount, and still confirms', async () => {
    const { onConfirm, confirm } = show(
      captured({
        state: 'NeedsReview',
        validation: {
          checks: [
            {
              name: 'line_discount',
              outcome: 'Failed',
              description: 'Line 1 lists 8.5 less 3, which is 5.5, but its amount is 2.5.',
              values: {},
            },
          ],
        },
        result: {
          ...captured().result,
          candidates: [candidate({ unitPrice: 2.4885, listUnitPrice: 8.5, discountAmount: null })],
        },
      }),
    )

    const warnings = screen.getByTestId('unseen-warnings')
    expect(warnings).toHaveTextContent('Line 1: the unit price 2.4885 will not be kept')
    expect(warnings).toHaveTextContent('Line 1: the discount (list price 8.5, discount none)')
    expect(screen.getByTestId('review-reasons')).toHaveTextContent('Line 1 lists 8.5 less 3')

    await userEvent.click(confirm)

    expect(onConfirm).toHaveBeenCalled()
  })

  it('shows no such warning when every unseen value can be kept', () => {
    show(
      captured({
        result: {
          ...captured().result,
          candidates: [candidate({ listUnitPrice: 3, discountAmount: 0.5 })],
        },
      }),
    )

    expect(screen.queryByTestId('unseen-warnings')).not.toBeInTheDocument()
  })
})

/**
 * Scenarios from browser-client, "A successful capture is presented for review": "An inferred unit
 * is shown as a guess" and "Choosing a unit clears the guess".
 */
describe('An inferred unit is shown as a guess', () => {
  function guessed() {
    return captured({
      result: {
        ...captured().result!,
        candidates: [candidate({ quantity: 0.482, unitRaw: 'LIT', unitInferred: true })],
      },
    })
  }

  it('marks a guessed unit as guessed from the quantity', () => {
    show(guessed())

    expect(within(line()).getByText(/guessed from the quantity/i)).toBeInTheDocument()
  })

  it('does not mark a matched unit', () => {
    show()

    expect(within(line()).queryByText(/guessed from the quantity/i)).not.toBeInTheDocument()
  })

  it('removes the mark when a unit is chosen', async () => {
    show(guessed())

    await userEvent.selectOptions(within(line()).getByLabelText(/unit/i), 'PCS')

    expect(within(line()).queryByText(/guessed from the quantity/i)).not.toBeInTheDocument()
  })
})

/** Scenarios from browser-client, "A line entered by hand is given a unit from its quantity". */
describe('A line entered by hand is given a unit from its quantity', () => {
  async function added() {
    show()
    await userEvent.click(screen.getByRole('button', { name: /add a line/i }))

    return within(screen.getAllByTestId('line')[1])
  }

  it.each([
    ['2', 'PCS'],
    ['0.482', 'KG'],
  ])('gives an added line of %s the unit %s, marked as a guess', async (quantity, unit) => {
    const entered = await added()

    await userEvent.type(entered.getByLabelText(/quantity/i), quantity)
    await userEvent.tab()

    expect(entered.getByLabelText('Unit')).toHaveValue(unit)
    expect(entered.getByText(/guessed from the quantity/i)).toBeInTheDocument()
  })

  it('guesses nothing while the quantity is still being typed', async () => {
    const entered = await added()

    await userEvent.type(entered.getByLabelText(/quantity/i), '0')

    expect(entered.getByLabelText('Unit')).toHaveValue('')
  })

  it('gives a failed capture its unit on the empty line', async () => {
    show(captured({ result: null, state: 'Failed', failureReason: 'The image could not be read.' }))

    await userEvent.type(within(line()).getByLabelText(/quantity/i), '1')
    await userEvent.tab()

    expect(within(line()).getByLabelText('Unit')).toHaveValue('PCS')
    expect(within(line()).getByText(/guessed from the quantity/i)).toBeInTheDocument()
  })
})
