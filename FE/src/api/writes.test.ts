import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { LedgerError } from './client'
import {
  addUnitAlias,
  addUser,
  createFamily,
  deleteFamily,
  renameFamily,
  setFamily,
  captureFiscal,
  captureReceipt,
  clearLedger,
  deletePurchase,
  deleteUser,
  markPurchaseReviewed,
  recordPurchase,
  removeUnitAlias,
  setAdministrator,
  updatePurchase,
} from './writes'

const fetchMock = vi.fn()

beforeEach(() => {
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  fetchMock.mockReset()
  vi.unstubAllGlobals()
})

function respondWith(body: unknown, init: { ok: boolean; status: number }) {
  fetchMock.mockResolvedValue({ ok: init.ok, status: init.status, json: async () => body })
}

const captured = {
  tempKey: '0f2b0a3c-0000-4000-8000-000000000001',
  state: 'Extracted',
  failureReason: null,
  result: null,
  validation: null,
  supplied: { ikof: null, jikr: null, issuerTaxNumber: null, createdAt: null, total: null },
  extracted: { ikof: null, jikr: null, issuerTaxNumber: null, createdAt: null, total: null },
  fiscalSource: 'None',
}

function image() {
  return new File(['bytes'], 'receipt.jpg', { type: 'image/jpeg' })
}

function sentForm() {
  const init = fetchMock.mock.calls[0][1] as RequestInit
  return init.body as FormData
}

describe('Capturing a receipt image', () => {
  it('posts the image as a file part to the capture endpoint', async () => {
    respondWith(captured, { ok: true, status: 200 })
    const file = image()

    await captureReceipt(file)

    const [path, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(path).toBe('http://ledger.test:9000/receipts/capture')
    expect(init.method).toBe('POST')
    expect(sentForm().get('file')).toBe(file)
  })

  it('returns the capture result the ledger reported', async () => {
    respondWith(captured, { ok: true, status: 200 })

    await expect(captureReceipt(image())).resolves.toEqual(captured)
  })

  it('sends the fiscal QR payload read at capture when there is one', async () => {
    respondWith(captured, { ok: true, status: 200 })

    await captureReceipt(image(), 'https://mapr.tax.gov.me/ic/#/verify?iic=abc&tin=02365928')

    // The payload verbatim, not fields parsed out of it: the server parses this format, so a
    // client and the server cannot drift about what it means (D30).
    expect(sentForm().get('fiscalQr')).toBe(
      'https://mapr.tax.gov.me/ic/#/verify?iic=abc&tin=02365928',
    )
  })

  it('sends no fiscal field when nothing was read', async () => {
    respondWith(captured, { ok: true, status: 200 })

    await captureReceipt(image())

    expect(sentForm().has('fiscalQr')).toBe(false)
  })

  it('surfaces a rejected upload in the ledger error the rest of the client uses', async () => {
    respondWith(
      {
        code: 'receipt.image_too_large',
        message: 'A receipt image may be at most 15 MB.',
        fields: {},
      },
      { ok: false, status: 400 },
    )

    const failure = await captureReceipt(image()).catch((error: unknown) => error)

    expect(failure).toBeInstanceOf(LedgerError)
    expect(failure).toMatchObject({ code: 'receipt.image_too_large', status: 400 })
  })

  it('invents no error code when the upload never reaches the ledger', async () => {
    fetchMock.mockRejectedValue(new TypeError('Failed to fetch'))

    const failure = await captureReceipt(image()).catch((error: unknown) => error)

    expect(failure).toBeInstanceOf(LedgerError)
    expect((failure as LedgerError).code).toBeNull()
    expect((failure as LedgerError).message).toMatch(/could not be reached/i)
  })
})

const recorded = {
  id: 41,
  occurredAt: '2026-09-03T10:15:00',
  amount: 12.5,
  merchantId: null,
  merchantRaw: 'Mercadona',
  hasReceiptImage: true,
  fiscal: null,
  extractionState: 'Extracted' as const,
  expenses: [],
  totalSaving: 0,
  savingPercentage: null,
  alreadyRecorded: false,
  merchant: null,
  merchantNewlyAdded: false,
}

const command = {
  amount: 12.5,
  expenses: [{ description: 'Bread', amount: 12.5 }],
  merchant: { text: 'Mercadona' },
  occurredAt: '2026-09-03T10:15:00',
  capture: {
    tempKey: captured.tempKey,
    state: 'Extracted' as const,
    failureReason: null,
    fiscalExtractedSource: 'None' as const,
  },
}

const payload =
  'https://mapr.tax.gov.me/ic/#/verify?iic=32AA324CFF5030271E16D59F7F8EF636&tin=02365928'

describe('Capturing a fiscal QR payload', () => {
  it('posts the payload as JSON to the fiscal capture endpoint', async () => {
    respondWith({ ...captured, tempKey: null }, { ok: true, status: 200 })

    await captureFiscal(payload)

    const [path, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(path).toBe('http://ledger.test:9000/receipts/capture-fiscal')
    expect(init.method).toBe('POST')
    expect(JSON.parse(init.body as string)).toEqual({ payload })
  })

  it('returns a capture that carries no temporary key', async () => {
    respondWith(
      {
        ...captured,
        tempKey: null,
        alreadyRecorded: { purchaseId: 7, occurredAt: '2026-08-29T14:59:22' },
      },
      { ok: true, status: 200 },
    )

    const result = await captureFiscal(payload)

    expect(result.tempKey).toBeNull()
    expect(result.alreadyRecorded).toEqual({ purchaseId: 7, occurredAt: '2026-08-29T14:59:22' })
  })

  it('surfaces a rejected payload in the ledger error the rest of the client uses', async () => {
    respondWith(
      { code: 'receipt_image.fiscal_payload_too_long', message: 'Too long.', fields: {} },
      { ok: false, status: 400 },
    )

    const failure = await captureFiscal(payload).catch((error: unknown) => error)

    expect(failure).toBeInstanceOf(LedgerError)
    expect(failure).toMatchObject({ code: 'receipt_image.fiscal_payload_too_long' })
  })
})

describe('Recording a purchase', () => {
  it('confirms a fiscal-only capture by its payload, with no temporary key', async () => {
    respondWith({ ...recorded, hasReceiptImage: false }, { ok: true, status: 201 })

    await recordPurchase({
      ...command,
      capture: { state: 'Extracted', fiscalSource: 'RetrievedFromService', fiscalPayload: payload },
    })

    const sent = JSON.parse(
      (fetchMock.mock.calls[0] as [string, RequestInit])[1].body as string,
    ) as {
      capture: Record<string, unknown>
    }
    expect(sent.capture).not.toHaveProperty('tempKey')
    expect(sent.capture.fiscalPayload).toBe(payload)
  })

  it('posts the command as JSON to the purchases endpoint', async () => {
    respondWith(recorded, { ok: true, status: 201 })

    await recordPurchase(command)

    const [path, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(path).toBe('http://ledger.test:9000/purchases')
    expect(init.method).toBe('POST')
    expect(JSON.parse(init.body as string)).toEqual(command)
  })

  it('returns the created purchase', async () => {
    respondWith(recorded, { ok: true, status: 201 })

    await expect(recordPurchase(command)).resolves.toEqual(recorded)
  })

  it('returns a purchase that was already recorded rather than treating it as a failure', async () => {
    respondWith({ ...recorded, alreadyRecorded: true }, { ok: true, status: 200 })

    await expect(recordPurchase(command)).resolves.toMatchObject({ alreadyRecorded: true })
  })

  it('surfaces a rejected recording in the ledger error the rest of the client uses', async () => {
    respondWith(
      {
        code: 'purchase.reconciliation_mismatch',
        message: 'The lines do not sum to the amount.',
        fields: {},
      },
      { ok: false, status: 400 },
    )

    const failure = await recordPurchase(command).catch((error: unknown) => error)

    expect(failure).toBeInstanceOf(LedgerError)
    expect(failure).toMatchObject({
      code: 'purchase.reconciliation_mismatch',
      message: 'The lines do not sum to the amount.',
    })
  })
})

const pack = {
  id: 2,
  code: 'PACK',
  name: 'Pack',
  symbol: 'pack',
  kind: 'Count' as const,
  isActive: true,
  aliases: ['kut', 'pak'],
}

describe('Managing unit aliases', () => {
  it('posts a new alias as JSON to the unit it belongs to', async () => {
    respondWith(pack, { ok: true, status: 200 })

    await addUnitAlias('PACK', 'kut')

    const [path, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(path).toBe('http://ledger.test:9000/units/PACK/aliases')
    expect(init.method).toBe('POST')
    expect(JSON.parse(init.body as string)).toEqual({ alias: 'kut' })
  })

  it('returns the unit with its aliases as the ledger now holds them', async () => {
    respondWith(pack, { ok: true, status: 200 })

    await expect(addUnitAlias('PACK', 'kut')).resolves.toEqual(pack)
  })

  it('surfaces a conflicting alias in the ledger error the rest of the client uses', async () => {
    respondWith(
      {
        code: 'unit_alias.conflict',
        message: "The alias 'kom' already belongs to Piece (PCS); remove it there first.",
        fields: {},
      },
      { ok: false, status: 409 },
    )

    const failure = await addUnitAlias('PACK', 'kom').catch((error: unknown) => error)

    expect(failure).toBeInstanceOf(LedgerError)
    expect(failure).toMatchObject({ code: 'unit_alias.conflict', status: 409 })
  })

  it('removes an alias with a DELETE naming it as a query parameter', async () => {
    fetchMock.mockResolvedValue({ ok: true, status: 204, json: async () => null })

    await removeUnitAlias('PCS', 't/k')

    // A query parameter, not a path segment: an alias may carry an inner slash (design D8).
    const [path, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(path).toBe('http://ledger.test:9000/units/PCS/aliases?alias=t%2Fk')
    expect(init.method).toBe('DELETE')
  })

  it('surfaces a removal the ledger refused', async () => {
    respondWith(
      { code: 'unit_alias.not_found', message: 'The unit PACK has no alias kom.', fields: {} },
      { ok: false, status: 404 },
    )

    const failure = await removeUnitAlias('PACK', 'kom').catch((error: unknown) => error)

    expect(failure).toMatchObject({ code: 'unit_alias.not_found', status: 404 })
  })

  it('invents no error code when the removal never reaches the ledger', async () => {
    fetchMock.mockRejectedValue(new TypeError('Failed to fetch'))

    const failure = await removeUnitAlias('PCS', 'kd').catch((error: unknown) => error)

    expect(failure).toBeInstanceOf(LedgerError)
    expect((failure as LedgerError).code).toBeNull()
  })
})

describe('Clearing the ledger', () => {
  it('sends a DELETE carrying the number of purchases it expects to delete', async () => {
    respondWith({ deleted: 12 }, { ok: true, status: 200 })

    await expect(clearLedger(12)).resolves.toBe(12)

    // A query parameter rather than a body: DELETE bodies are dropped by too many intermediaries.
    const [path, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(path).toBe('http://ledger.test:9000/purchases?expectedCount=12')
    expect(init.method).toBe('DELETE')
    expect(init.body).toBeUndefined()
  })

  it('surfaces a stale count with the code and message the ledger sent', async () => {
    respondWith(
      {
        code: 'purchase.clear.count_mismatch',
        message: 'The ledger holds 13 purchases, not 12. Nothing was deleted.',
        fields: { expectedCount: 12, currentCount: 13 },
      },
      { ok: false, status: 409 },
    )

    const failure = await clearLedger(12).catch((error: unknown) => error)

    expect(failure).toBeInstanceOf(LedgerError)
    expect((failure as LedgerError).code).toBe('purchase.clear.count_mismatch')
    expect((failure as LedgerError).message).toBe(
      'The ledger holds 13 purchases, not 12. Nothing was deleted.',
    )
  })

  it('reports a ledger it could not reach', async () => {
    fetchMock.mockRejectedValue(new TypeError('Failed to fetch'))

    await expect(clearLedger(1)).rejects.toThrow('The ledger could not be reached.')
  })
})

describe('Revising a purchase', () => {
  const revision = {
    occurredAt: '2026-08-18T09:00',
    amount: 13.1,
    merchant: null,
    expenses: [{ description: 'Bread', amount: 13.1, quantity: 1, unitCode: 'PCS' }],
  }

  it('puts the whole purchase as JSON to its own address', async () => {
    respondWith({ id: 42, amount: 13.1 }, { ok: true, status: 200 })

    await expect(updatePurchase(42, revision)).resolves.toEqual({ id: 42, amount: 13.1 })

    const [path, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(path).toBe('http://ledger.test:9000/purchases/42')
    expect(init.method).toBe('PUT')
    expect(JSON.parse(init.body as string)).toEqual(revision)
  })

  it('carries the purchase a revision collided with, as the ledger named it', async () => {
    respondWith(
      {
        code: 'purchase.occurrence_conflict',
        message: 'Purchase 7 already occurred at 2026-08-18 09:00 for 13.10. Nothing was changed.',
        fields: { conflictingPurchaseId: 7 },
      },
      { ok: false, status: 409 },
    )

    const failure = (await updatePurchase(42, revision).catch(
      (error: unknown) => error,
    )) as LedgerError

    expect(failure).toBeInstanceOf(LedgerError)
    expect(failure.code).toBe('purchase.occurrence_conflict')
    expect(failure.fields.conflictingPurchaseId).toBe(7)
  })
})

describe('Deleting a purchase', () => {
  it('sends a DELETE to its own address and expects no body back', async () => {
    fetchMock.mockResolvedValue({
      ok: true,
      status: 204,
      json: async () => Promise.reject(new Error('no body')),
    })

    await expect(deletePurchase(42)).resolves.toBeUndefined()

    const [path, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(path).toBe('http://ledger.test:9000/purchases/42')
    expect(init.method).toBe('DELETE')
  })

  it('surfaces a purchase that is already gone', async () => {
    respondWith(
      {
        code: 'purchase.not_found',
        message: 'There is no purchase with identifier 42.',
        fields: {},
      },
      { ok: false, status: 404 },
    )

    const failure = (await deletePurchase(42).catch((error: unknown) => error)) as LedgerError

    expect(failure.code).toBe('purchase.not_found')
  })

  it('reports a ledger it could not reach', async () => {
    fetchMock.mockRejectedValue(new TypeError('Failed to fetch'))

    await expect(deletePurchase(42)).rejects.toThrow('The ledger could not be reached.')
  })
})

describe('Accepting a purchase as it stands', () => {
  it("posts to the purchase's reviewed address and returns the purchase", async () => {
    respondWith({ id: 42, extractionState: 'Reviewed' }, { ok: true, status: 200 })

    await expect(markPurchaseReviewed(42)).resolves.toEqual({ id: 42, extractionState: 'Reviewed' })

    const [path, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(path).toBe('http://ledger.test:9000/purchases/42/reviewed')
    expect(init.method).toBe('POST')
  })
})

describe('Managing users', () => {
  const friend = {
    id: 2,
    email: 'friend@example.com',
    isAdmin: false,
    hasMcpKey: false,
    family: null,
  }

  function request() {
    const [path, init] = fetchMock.mock.calls[0] as [string, RequestInit]

    return { path, method: init.method, body: init.body }
  }

  it('adds a user by email address', async () => {
    respondWith(friend, { ok: true, status: 201 })

    await expect(addUser('friend@example.com')).resolves.toEqual(friend)

    expect(request()).toEqual({
      path: 'http://ledger.test:9000/users',
      method: 'POST',
      body: JSON.stringify({ email: 'friend@example.com' }),
    })
  })

  it('sets whether a user is an administrator', async () => {
    respondWith({ ...friend, isAdmin: true }, { ok: true, status: 200 })

    await expect(setAdministrator(2, true)).resolves.toEqual({ ...friend, isAdmin: true })

    expect(request()).toEqual({
      path: 'http://ledger.test:9000/users/2/admin',
      method: 'PUT',
      body: JSON.stringify({ isAdmin: true }),
    })
  })

  it('deletes a user and expects no body back', async () => {
    fetchMock.mockResolvedValue({
      ok: true,
      status: 204,
      json: async () => Promise.reject(new Error('no body')),
    })

    await expect(deleteUser(2)).resolves.toBeUndefined()

    expect(request()).toMatchObject({
      path: 'http://ledger.test:9000/users/2',
      method: 'DELETE',
    })
  })

  it.each([
    ['adding', () => addUser('friend@example.com'), 'user.exists'],
    ['setting administrator', () => setAdministrator(2, false), 'user.last_administrator'],
    ['deleting', () => deleteUser(2), 'user.owns_purchases'],
  ])("surfaces the ledger's own words when %s is rejected", async (_, act, code) => {
    respondWith({ code, message: 'Refused, and why.', fields: {} }, { ok: false, status: 409 })

    const failure = (await act().catch((error: unknown) => error)) as LedgerError

    expect(failure).toBeInstanceOf(LedgerError)
    expect(failure.code).toBe(code)
    expect(failure.message).toBe('Refused, and why.')
  })
})

describe('Managing families', () => {
  const home = { id: 1, name: 'Home', memberCount: 0 }

  function request() {
    const [path, init] = fetchMock.mock.calls[0] as [string, RequestInit]

    return { path, method: init.method, body: init.body }
  }

  it.each([
    ['creates one by name', () => createFamily('Home'), '/families', 'POST', { name: 'Home' }],
    ['renames one', () => renameFamily(1, 'Home'), '/families/1', 'PUT', { name: 'Home' }],
    ['puts a user in one', () => setFamily(2, 1), '/users/2/family', 'PUT', { familyId: 1 }],
    [
      'takes a user out, saying so rather than leaving it unsaid',
      () => setFamily(2, null),
      '/users/2/family',
      'PUT',
      { familyId: null },
    ],
  ])('%s', async (_, act, path, method, body) => {
    respondWith(home, { ok: true, status: 200 })

    await act()

    expect(request()).toEqual({
      path: `http://ledger.test:9000${path}`,
      method,
      body: JSON.stringify(body),
    })
  })

  it('deletes one and expects no body back', async () => {
    fetchMock.mockResolvedValue({
      ok: true,
      status: 204,
      json: async () => Promise.reject(new Error('no body')),
    })

    await expect(deleteFamily(1)).resolves.toBeUndefined()

    expect(request()).toMatchObject({
      path: 'http://ledger.test:9000/families/1',
      method: 'DELETE',
    })
  })
})
