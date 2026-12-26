import { describe, expect, it } from 'vitest'

import type {
  CaptureResult,
  ExtractionCandidateView,
  MerchantView,
  PurchaseView,
} from '../api/types'

import {
  confirmationOf,
  type EditableLine,
  type Edits,
  editsFromPurchase,
  emptyLine,
  isValid,
  lineBalance,
  lineOf,
  revisionOf,
  unseenWarnings,
  validate,
  withChange,
  withGuessedUnit,
} from './review'

/**
 * Scenarios from browser-client: "The review screen refuses an incomplete purchase" and the parts
 * of "Invalid values are marked on the inputs at fault" that are decidable without rendering.
 */
function line(overrides: Partial<EditableLine> = {}): EditableLine {
  return {
    ...emptyLine(1),
    description: 'Bananas',
    amount: '1.06',
    quantity: '0.482',
    unitCode: 'KG',
    ...overrides,
  }
}

function edits(overrides: Partial<Edits> = {}): Edits {
  return {
    lines: [line()],
    amount: '1.06',
    merchant: '',
    occurredAt: '2026-08-19T14:03',
    dateEdited: false,
    ...overrides,
  }
}

const noFiscalDate: CaptureResult['extracted'] = {
  ikof: null,
  jikr: null,
  issuerTaxNumber: null,
  createdAt: null,
  total: null,
}

describe('validate', () => {
  it('reports every required value when nothing is filled in', () => {
    const errors = validate(edits({ lines: [emptyLine(1)], amount: '', occurredAt: '' }))

    expect(errors.amount).toBeDefined()
    expect(errors.occurredAt).toBeDefined()
    expect(errors.byLine.get(1)?.description).toBeDefined()
    expect(errors.byLine.get(1)?.amount).toBeDefined()
    expect(errors.byLine.get(1)?.quantity).toBeDefined()
    expect(errors.byLine.get(1)?.unitCode).toBeDefined()
  })

  it('reports every offending value at once, across lines', () => {
    const errors = validate(
      edits({
        lines: [line({ key: 1, amount: '' }), line({ key: 2, description: '', unitCode: '' })],
      }),
    )

    expect(errors.byLine.get(1)?.amount).toBeDefined()
    expect(errors.byLine.get(2)?.description).toBeDefined()
    expect(errors.byLine.get(2)?.unitCode).toBeDefined()
  })

  it('refuses a purchase with no lines', () => {
    const errors = validate(edits({ lines: [] }))

    expect(errors.lines).toBeDefined()
  })

  it('accepts a description of 200 characters and refuses 201', () => {
    const at = validate(edits({ lines: [line({ description: 'x'.repeat(200) })] }))
    const over = validate(edits({ lines: [line({ description: 'x'.repeat(201) })] }))

    expect(at.byLine.get(1)?.description).toBeUndefined()
    expect(over.byLine.get(1)?.description).toBeDefined()
  })

  it('measures the description limit after trimming', () => {
    const errors = validate(edits({ lines: [line({ description: `  ${'x'.repeat(200)}  ` })] }))

    expect(errors.byLine.get(1)?.description).toBeUndefined()
  })

  it('requires a unit but not a category', () => {
    const withoutUnit = validate(edits({ lines: [line({ unitCode: '' })] }))
    const withoutCategory = validate(edits({ lines: [line({ categoryCode: '' })] }))

    expect(withoutUnit.byLine.get(1)?.unitCode).toBeDefined()

    // A category is not among the faults a line can have at all, which is the point: nothing
    // decides twice whether it is optional.
    expect(hasAny(withoutCategory)).toBe(false)
  })

  it('does not block confirmation on the values that are optional', () => {
    const errors = validate(edits({ merchant: '', lines: [line({ categoryCode: '' })] }))

    expect(hasAny(errors)).toBe(false)
  })

  it('accepts a date the receipt established and the user left alone', () => {
    const errors = validate(
      edits({ occurredAt: '2026-08-19T14:03', dateEdited: false }),
      '2026-08-19 14:03:00',
    )

    expect(errors.occurredAt).toBeUndefined()
  })

  it('reports a missing date where the receipt carried none', () => {
    const errors = validate(edits({ occurredAt: '', dateEdited: true }), noFiscalDate.createdAt)

    expect(errors.occurredAt).toBeDefined()
  })

  it.each([
    ['blank', ''],
    ['not a number', 'twelve'],
    ['negative', '-1'],
  ])('refuses an amount that is %s', (_name, value) => {
    const purchase = validate(edits({ amount: value }))
    const expense = validate(edits({ lines: [line({ amount: value })] }))

    expect(purchase.amount).toBeDefined()
    expect(expense.byLine.get(1)?.amount).toBeDefined()
  })

  it.each([
    ['blank', ''],
    ['not a number', 'two'],
    ['negative', '-2'],
  ])('refuses a quantity that is %s', (_name, value) => {
    const errors = validate(edits({ lines: [line({ quantity: value })] }))

    expect(errors.byLine.get(1)?.quantity).toBeDefined()
  })

  it('accepts a zero amount and a fractional quantity', () => {
    const errors = validate(
      edits({ amount: '0', lines: [line({ amount: '0', quantity: '0.482' })] }),
    )

    expect(hasAny(errors)).toBe(false)
  })
})

function hasAny(errors: ReturnType<typeof validate>): boolean {
  return (
    errors.amount !== undefined ||
    errors.occurredAt !== undefined ||
    errors.lines !== undefined ||
    [...errors.byLine.values()].some(line => Object.keys(line).length > 0)
  )
}

describe('confirmationOf', () => {
  const payload =
    'https://mapr.tax.gov.me/ic/#/verify?iic=32AA324CFF5030271E16D59F7F8EF636&tin=02365928'

  function fiscalCapture(overrides: Partial<CaptureResult> = {}): CaptureResult {
    return {
      tempKey: null,
      state: 'Extracted',
      failureReason: null,
      result: null,
      validation: null,
      supplied: { ...noFiscalDate, ikof: '32AA324CFF5030271E16D59F7F8EF636' },
      extracted: { ...noFiscalDate, jikr: 'a1b2c3d4-0000-0000-0000-000000000000' },
      fiscalSource: 'RetrievedFromService',
      fiscalPayload: payload,
      alreadyRecorded: null,
      ...overrides,
    }
  }

  it('confirms a fiscal-only capture by its payload, sending no temporary key', () => {
    const request = confirmationOf(fiscalCapture(), edits())

    expect(request.capture).not.toHaveProperty('tempKey')
    expect(request.capture?.fiscalPayload).toBe(payload)
    expect(request.capture?.jikr).toBe('a1b2c3d4-0000-0000-0000-000000000000')
  })

  it('confirms an image capture by its temporary key, as before', () => {
    const request = confirmationOf(
      fiscalCapture({ tempKey: '0f2b0a3c-0000-4000-8000-000000000001' }),
      edits(),
    )

    expect(request.capture?.tempKey).toBe('0f2b0a3c-0000-4000-8000-000000000001')
  })
})

describe('Values the review screen does not show', () => {
  it('are warned about where the ledger would not keep them', () => {
    expect(
      unseenWarnings([
        line({ unitPrice: 4.4885 }),
        line({ listUnitPrice: 8.5, discountAmount: null }),
        line({ listUnitPrice: 2.16, discountAmount: -0.41 }),
        line({ listUnitPrice: 8.5, discountAmount: 4.01, unitPrice: 4.49 }),
      ]),
    ).toEqual([
      'Line 1: the unit price 4.4885 will not be kept, as it has more than two decimal places.',
      'Line 2: the discount (list price 8.5, discount none) will not be kept, as only one of the list price and the discount was read.',
      'Line 3: the discount (list price 2.16, discount -0.41) will not be kept, as it is negative.',
    ])
  })

  it('never make the edits invalid', () => {
    expect(
      isValid(validate(edits({ lines: [line({ unitPrice: 4.4885, listUnitPrice: 8.5 })] }))),
    ).toBe(true)
  })
})

/**
 * Scenarios from browser-client, "A successful capture is presented for review": "An untouched
 * inferred unit is confirmed as inferred", "Choosing a unit clears the guess" and "Editing the
 * quantity does not re-infer".
 */
describe('An inferred unit', () => {
  function inferred(overrides: Partial<ExtractionCandidateView> = {}): ExtractionCandidateView {
    return {
      lineNumber: 1,
      description: 'Deposit',
      amount: 0.2,
      quantity: 1,
      unitPrice: null,
      listUnitPrice: null,
      discountAmount: null,
      taxRatePercent: null,
      categoryRaw: null,
      unitRaw: 'Pfand',
      categoryId: null,
      unitId: 1,
      provenance: {},
      reportedConfidence: {},
      unitInferred: true,
      ...overrides,
    }
  }

  const codeOfUnit = (id: number | null) => (id === 1 ? 'PCS' : '')
  const noCategory = () => ''

  it('is carried from the candidate onto the line', () => {
    const editable = lineOf(inferred(), noCategory, codeOfUnit)

    expect(editable.unitCode).toBe('PCS')
    expect(editable.unitInferred).toBe(true)
  })

  it('is not set on a matched candidate or on a line added by hand', () => {
    expect(lineOf(inferred({ unitInferred: false }), noCategory, codeOfUnit).unitInferred).toBe(
      false,
    )
    expect(emptyLine(1).unitInferred).toBe(false)
  })

  it('is confirmed as inferred while untouched', () => {
    const request = confirmationOf(
      captureOf(),
      edits({ lines: [line({ unitCode: 'PCS', quantity: '1', unitInferred: true })] }),
    )

    expect(request.expenses[0]?.unitCode).toBe('PCS')
    expect(request.expenses[0]?.unitInferred).toBe(true)
  })

  it('is cleared when a unit is chosen', () => {
    const chosen = withChange(line({ unitCode: 'KG', unitInferred: true }), 'unitCode', 'L')

    expect(chosen.unitCode).toBe('L')
    expect(chosen.unitInferred).toBe(false)

    const request = confirmationOf(captureOf(), edits({ lines: [chosen] }))
    expect(request.expenses[0]?.unitInferred).toBe(false)
  })

  it('is not re-inferred when the quantity is edited', () => {
    const edited = withChange(
      line({ unitCode: 'PCS', quantity: '1', unitInferred: true }),
      'quantity',
      '0.482',
    )

    expect(edited.quantity).toBe('0.482')
    expect(edited.unitCode).toBe('PCS')
    expect(edited.unitInferred).toBe(true)
  })

  function captureOf(): CaptureResult {
    return {
      tempKey: '0f2b0a3c-0000-4000-8000-000000000001',
      state: 'Extracted',
      failureReason: null,
      result: null,
      validation: null,
      supplied: noFiscalDate,
      extracted: noFiscalDate,
      fiscalSource: 'DecodedFromCode',
      fiscalPayload: null,
      alreadyRecorded: null,
    }
  }
})

/**
 * Scenarios from browser-client, "The review screen refuses an incomplete purchase": "Pieces with a
 * fractional quantity are refused", "Pieces with a whole quantity are accepted", "A fiscal line
 * printed in pieces with a fractional quantity must be corrected" and "Other units allow fractional
 * quantities".
 */
describe('Pieces need a whole quantity', () => {
  it('refuses pieces with a fractional quantity, on the unit', () => {
    const errors = validate(edits({ lines: [line({ unitCode: 'PCS', quantity: '0.482' })] }))

    expect(errors.byLine.get(1)?.unitCode).toMatch(/whole/i)
    expect(isValid(errors)).toBe(false)
  })

  it('accepts pieces with a whole quantity', () => {
    const errors = validate(
      edits({ lines: [line({ unitCode: 'PCS', quantity: '3', amount: '1.06' })] }),
    )

    expect(isValid(errors)).toBe(true)
  })

  it('refuses a fiscal line printed in pieces with a fractional quantity until it is corrected', () => {
    const errors = validate(
      edits({ lines: [line({ unitCode: 'PCS', quantity: '0.350', unitRaw: 'KOM' })] }),
    )

    expect(errors.byLine.get(1)?.unitCode).toMatch(/whole/i)
  })

  it('allows a fractional quantity in any other unit', () => {
    const errors = validate(edits({ lines: [line({ unitCode: 'PACK', quantity: '0.5' })] }))

    expect(isValid(errors)).toBe(true)
  })
})

/**
 * Scenarios from browser-client, "A line entered by hand is given a unit from its quantity", as far
 * as they are decidable without rendering.
 */
describe('A line entered by hand is given a unit from its quantity', () => {
  const active = ['KG', 'L', 'PCS']

  function added(quantity: string): EditableLine {
    return withChange(emptyLine(1), 'quantity', quantity)
  }

  it('guesses pieces from a whole quantity', () => {
    expect(withGuessedUnit(added('2'), active)).toMatchObject({
      unitCode: 'PCS',
      unitInferred: true,
    })
  })

  it('guesses kilograms from a fractional quantity', () => {
    expect(withGuessedUnit(added('0.482'), active)).toMatchObject({
      unitCode: 'KG',
      unitInferred: true,
    })
  })

  it.each(['', '  ', '-1', 'two'])('guesses nothing from the quantity "%s"', quantity => {
    expect(withGuessedUnit(added(quantity), active)).toMatchObject({
      unitCode: '',
      unitInferred: false,
    })
  })

  it('still guesses once a valid quantity follows an invalid one', () => {
    const left = withGuessedUnit(added('-1'), active)

    expect(withGuessedUnit(withChange(left, 'quantity', '1'), active).unitCode).toBe('PCS')
  })

  it('keeps a unit chosen first', () => {
    const chosen = withChange(withChange(emptyLine(1), 'unitCode', 'L'), 'quantity', '2')

    expect(withGuessedUnit(chosen, active)).toMatchObject({ unitCode: 'L', unitInferred: false })
  })

  it('does not guess again when the quantity is edited', () => {
    const guessed = withGuessedUnit(added('1'), active)
    const edited = withGuessedUnit(withChange(guessed, 'quantity', '0.482'), active)

    expect(edited).toMatchObject({ unitCode: 'PCS', unitInferred: true })
  })

  it('does not restore a unit the user cleared', () => {
    const cleared = withChange(withGuessedUnit(added('1'), active), 'unitCode', '')

    expect(withGuessedUnit(cleared, active)).toMatchObject({ unitCode: '', unitInferred: false })
  })

  it('never guesses for a line extraction proposed', () => {
    const proposed = lineOf(
      {
        lineNumber: 1,
        description: 'Deposit',
        amount: 0.2,
        quantity: 1,
        unitPrice: null,
        listUnitPrice: null,
        discountAmount: null,
        taxRatePercent: null,
        categoryRaw: null,
        unitRaw: null,
        categoryId: null,
        unitId: null,
        provenance: {},
        reportedConfidence: {},
        unitInferred: false,
      },
      () => '',
      () => '',
    )

    expect(withGuessedUnit(proposed, active).unitCode).toBe('')
  })

  it('guesses nothing where the unit is not active', () => {
    expect(withGuessedUnit(added('2'), ['KG', 'L']).unitCode).toBe('')
    expect(withGuessedUnit(added('0.482'), ['L', 'PCS']).unitCode).toBe('')
  })
})

describe('How the lines stand against the total', () => {
  it('reports nothing left where the lines add up to the total', () => {
    expect(lineBalance(edits())).toEqual({ assigned: 1.06, total: 1.06, remaining: 0 })
  })

  it('counts in cents, so decimal amounts add up exactly', () => {
    const balance = lineBalance(
      edits({
        amount: '0.3',
        lines: [line({ key: 1, amount: '0.1' }), line({ key: 2, amount: '0.2' })],
      }),
    )

    expect(balance?.remaining).toBe(0)
  })

  it('reports what is still to be assigned while the lines fall short', () => {
    const balance = lineBalance(
      edits({ amount: '43.50', lines: [line({ amount: '41.2' }), line({ key: 2, amount: '' })] }),
    )

    expect(balance).toEqual({ assigned: 41.2, total: 43.5, remaining: 2.3 })
  })

  it('reports a negative remainder once the lines exceed the total', () => {
    expect(lineBalance(edits({ amount: '1', lines: [line({ amount: '1.25' })] }))?.remaining).toBe(
      -0.25,
    )
  })

  it('has no balance while the total is not a number', () => {
    expect(lineBalance(edits({ amount: '' }))).toBeNull()
    expect(lineBalance(edits({ amount: 'abc' }))).toBeNull()
  })
})

/**
 * Scenarios from add-purchase-review-and-edit, browser-client: "A saved purchase can be edited" — the
 * form starts from the saved purchase — and the revision it sends.
 */
describe('Editing a saved purchase', () => {
  const aroma: MerchantView = {
    id: 7,
    name: 'Aroma',
    taxId: '02440261',
    parentId: null,
    parentName: null,
    isActive: true,
  }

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
          categoryRaw: 'eggs',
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
          unitId: null,
          unitPrice: null,
          categoryId: null,
          categoryRaw: null,
          unitRaw: null,
          listUnitPrice: 1.2,
          discountAmount: 0.2,
          discountPercentage: 16.67,
        },
      ],
      totalSaving: 0.2,
      savingPercentage: 5.41,
      extractionState: 'NeedsReview',
      recordedBy: 'owner@example.com',
      isMine: true,
      alsoRecordedBy: null,
      ...overrides,
    }
  }

  const codeOfCategory = (id: number | null) => (id === 3 ? 'FOOD' : '')
  const codeOfUnit = (id: number | null) => (id === 1 ? 'PCS' : '')

  it('starts from the saved date, amount, merchant text and lines', () => {
    const started = editsFromPurchase(saved(), codeOfCategory, codeOfUnit, [aroma])

    expect(started.occurredAt).toBe('2026-08-19T14:03')
    expect(started.amount).toBe('3.5')
    expect(started.merchant).toBe('AROMA MARKET 034')
    expect(started.lines.map(each => each.description)).toEqual(['JAJA', 'HLJEB'])
    expect(started.lines[0]).toMatchObject({
      amount: '2.5',
      quantity: '10',
      unitCode: 'PCS',
      categoryCode: 'FOOD',
      unitRaw: 'KOM',
      categoryRaw: 'eggs',
    })
  })

  it('marks no saved unit as a guess and guesses none', () => {
    const started = editsFromPurchase(saved(), codeOfCategory, codeOfUnit, [aroma])

    expect(started.lines.every(each => !each.unitInferred && !each.unitGuessable)).toBe(true)
  })

  it('falls back to the merchant name where nothing was printed', () => {
    const started = editsFromPurchase(saved({ merchantRaw: null }), codeOfCategory, codeOfUnit, [
      aroma,
    ])

    expect(started.merchant).toBe('Aroma')
  })

  it('gives each line its own key, so a new line does not collide with one', () => {
    const keys = editsFromPurchase(saved(), codeOfCategory, codeOfUnit, []).lines.map(
      each => each.key,
    )

    expect(new Set(keys).size).toBe(keys.length)
  })

  it('sends every field, with the date as the user holds it', () => {
    const purchase = saved()
    const started = editsFromPurchase(purchase, codeOfCategory, codeOfUnit, [aroma])

    const revision = revisionOf({ ...started, occurredAt: '2026-08-18T09:00' }, purchase, [aroma])

    expect(revision.occurredAt).toBe('2026-08-18T09:00')
    expect(revision.amount).toBe(3.5)
    expect(revision.expenses).toHaveLength(2)
    expect(revision.expenses[0]).toMatchObject({
      description: 'JAJA',
      amount: 2.5,
      quantity: 10,
      unitCode: 'PCS',
      categoryCode: 'FOOD',
      unitRaw: 'KOM',
      categoryRaw: 'eggs',
      unitPrice: 0.25,
    })
    expect(revision.expenses[1]).toMatchObject({ listUnitPrice: 1.2, discountAmount: 0.2 })
    expect(revision.expenses.every(each => each.unitInferred === undefined)).toBe(true)
  })

  it('keeps the merchant it had while its text is unchanged, by sending its tax number', () => {
    const purchase = saved()
    const started = editsFromPurchase(purchase, codeOfCategory, codeOfUnit, [aroma])

    expect(revisionOf(started, purchase, [aroma]).merchant).toEqual({
      text: 'AROMA MARKET 034',
      taxId: '02440261',
    })
  })

  it('sends a changed merchant as text alone, to be matched afresh', () => {
    const purchase = saved()
    const started = editsFromPurchase(purchase, codeOfCategory, codeOfUnit, [aroma])

    expect(revisionOf({ ...started, merchant: 'Voli' }, purchase, [aroma]).merchant).toEqual({
      text: 'Voli',
    })
  })

  it('clears the merchant when the field is emptied', () => {
    const purchase = saved()
    const started = editsFromPurchase(purchase, codeOfCategory, codeOfUnit, [aroma])

    expect(revisionOf({ ...started, merchant: '  ' }, purchase, [aroma]).merchant).toBeNull()
  })
})
