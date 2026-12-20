import { failureOf, LedgerError, ledgerUrl, send } from './client'
import type {
  CaptureResult,
  ExtractionState,
  FiscalSource,
  MerchantView,
  PurchaseView,
  UnitView,
} from './types'

/**
 * What a client read from a receipt's fiscal QR before uploading it: the payload verbatim, not the
 * identifiers parsed out of it. The server parses it, so this format's two traps — parameters in
 * the URL fragment, and a '+' in the timestamp's offset that any form decoder eats — are handled in
 * one place rather than two (D30).
 */
export type SuppliedFiscalPayload = string

/**
 * Uploads one image and waits for extraction, which the endpoint runs before it answers. It does
 * not go through {@link send}: the body is multipart, and the browser has to set the boundary
 * itself, so a content type must not be named here.
 */
export async function captureReceipt(
  file: File,
  fiscalQr?: SuppliedFiscalPayload,
): Promise<CaptureResult> {
  const form = new FormData()
  form.append('file', file)

  // Absent rather than empty: an empty form field would assert a payload that was never read.
  if (fiscalQr) {
    form.append('fiscalQr', fiscalQr)
  }

  const url = ledgerUrl('/receipts/capture')
  let response: Response

  try {
    response = await fetch(url, {
      method: 'POST',
      headers: { accept: 'application/json' },
      body: form,
    })
  } catch {
    throw new LedgerError('The ledger could not be reached.')
  }

  if (!response.ok) {
    throw await failureOf(response)
  }

  return (await response.json()) as CaptureResult
}

/**
 * Sends a fiscal QR payload read live, on its own, and waits for the invoice the ledger fetches for
 * it. Nothing is stored, so the result carries no temporary key; a `Failed` result is the cue to ask
 * for a photograph instead.
 */
export function captureFiscal(payload: SuppliedFiscalPayload): Promise<CaptureResult> {
  return send<CaptureResult>('/receipts/capture-fiscal', { payload })
}

/**
 * One line of a purchase as it is submitted. `categoryRaw`/`unitRaw` travel beside the matched
 * codes always, because a match must never erase what the receipt printed.
 */
export interface ExpenseRequest {
  description: string
  amount: number
  quantity?: number | null
  unitCode?: string | null
  unitPrice?: number | null
  categoryCode?: string | null
  categoryRaw?: string | null
  unitRaw?: string | null
  listUnitPrice?: number | null
  discountAmount?: number | null
  /** The unit is still the one extraction guessed, untouched by the user, so it teaches no alias. */
  unitInferred?: boolean
}

/** A merchant as free text, matched or created server-side. */
export interface MerchantRequest {
  text: string
  taxId?: string | null
}

/**
 * What a client resubmits from a capture response in order to confirm it: the temporary key of an
 * image capture, or the payload of a fiscal one. Nothing about a capture
 * is held server-side, so this echo is the only way the server learns the extraction outcome
 * again — which is why none of it may be re-derived from what the user edited.
 */
export interface CapturedReceiptRequest {
  /** Absent for a capture of a fiscal QR payload alone, which stored no image (D38). */
  tempKey?: string | null
  state: ExtractionState
  failureReason?: string | null

  /** Absent from the fiscal code and printed nowhere the server can read it (D24). */
  jikr?: string | null

  fiscalSource?: FiscalSource

  /**
   * The payload verbatim. The server parses the invoice code, issuer tax number, creation timestamp
   * and total out of it, so none of those is sent as a field of its own (D30, D32).
   */
  fiscalPayload?: string | null
}

/**
 * `occurredAt` may be omitted only when `capture` is supplied and its fiscal QR decoded an invoice
 * creation timestamp; the API rejects the request otherwise.
 */
export interface RecordPurchaseRequest {
  amount: number
  expenses: ExpenseRequest[]
  merchant?: MerchantRequest | null
  occurredAt?: string | null
  capture?: CapturedReceiptRequest | null
}

/** A recorded purchase, with `alreadyRecorded` telling the two success outcomes apart (D3). */
export interface RecordPurchaseResponse extends PurchaseView {
  alreadyRecorded: boolean
  merchant: MerchantView | null
  merchantNewlyAdded: boolean
}

/** Records a purchase, with its captured receipt attached where one is carried. */
export function recordPurchase(command: RecordPurchaseRequest): Promise<RecordPurchaseResponse> {
  return send<RecordPurchaseResponse>('/purchases', command)
}

/**
 * A revision of a recorded purchase, stated whole. Every line the purchase should keep is sent; a
 * line left out is removed. An omitted merchant leaves the purchase with none.
 */
export interface UpdatePurchaseRequest {
  occurredAt: string
  amount: number
  expenses: ExpenseRequest[]
  merchant?: MerchantRequest | null
}

/** Revises a purchase, answering with it as the ledger now holds it. */
export function updatePurchase(id: number, revision: UpdatePurchaseRequest): Promise<PurchaseView> {
  return send<PurchaseView>(`/purchases/${id}`, revision, { method: 'PUT' })
}

/** Accepts a purchase that needs review as it stands, answering with it reviewed. */
export function markPurchaseReviewed(id: number): Promise<PurchaseView> {
  return send<PurchaseView>(`/purchases/${id}/reviewed`, {})
}

/**
 * Deletes one purchase, permanently. Not through {@link send}: a delete answers with no body. A
 * purchase already gone is refused with `purchase.not_found`.
 */
export async function deletePurchase(id: number): Promise<void> {
  const url = ledgerUrl(`/purchases/${id}`)
  let response: Response

  try {
    response = await fetch(url, { method: 'DELETE', headers: { accept: 'application/json' } })
  } catch {
    throw new LedgerError('The ledger could not be reached.')
  }

  if (!response.ok) {
    throw await failureOf(response)
  }
}

/** Adds a spelling to a unit, answering with the unit and every alias it now has. */
export function addUnitAlias(unitCode: string, alias: string): Promise<UnitView> {
  return send<UnitView>(`/units/${encodeURIComponent(unitCode)}/aliases`, { alias })
}

/**
 * Removes a spelling from a unit. Expenses already matched through it are left as they are. Not
 * through {@link send}: a removal answers with no body at all. The alias travels as a query
 * parameter because it may carry an inner slash, which a path segment does not round-trip.
 */
export async function removeUnitAlias(unitCode: string, alias: string): Promise<void> {
  const query = new URLSearchParams({ alias })
  const url = ledgerUrl(`/units/${encodeURIComponent(unitCode)}/aliases?${query.toString()}`)
  let response: Response

  try {
    response = await fetch(url, { method: 'DELETE', headers: { accept: 'application/json' } })
  } catch {
    throw new LedgerError('The ledger could not be reached.')
  }

  if (!response.ok) {
    throw await failureOf(response)
  }
}

/**
 * Deletes every purchase, provided the ledger still holds exactly `expectedCount` of them, and
 * resolves to how many went. The count travels as a query parameter, because DELETE bodies are
 * dropped by too many intermediaries. A ledger that changed since it was counted refuses with
 * `purchase.clear.count_mismatch` and deletes nothing.
 */
export async function clearLedger(expectedCount: number): Promise<number> {
  const query = new URLSearchParams({ expectedCount: String(expectedCount) })
  const url = ledgerUrl(`/purchases?${query.toString()}`)
  let response: Response

  try {
    response = await fetch(url, { method: 'DELETE', headers: { accept: 'application/json' } })
  } catch {
    throw new LedgerError('The ledger could not be reached.')
  }

  if (!response.ok) {
    throw await failureOf(response)
  }

  const { deleted } = (await response.json()) as { deleted: number }

  return deleted
}
