import { read, readBlob } from './client'
import type { CategoryView, MerchantView, PurchaseView, UnitView } from './types'

/** A range of occurrence dates, as the API's `DateOnly` query parameters: `yyyy-MM-dd`. */
export interface DateRange {
  from: string
  to: string
}

/** Purchases occurring in a date range, most recent first — the order the API already returns. */
export function listPurchases(range: DateRange): Promise<PurchaseView[]> {
  const query = new URLSearchParams({ from: range.from, to: range.to })

  return read<PurchaseView[]>(`/purchases?${query.toString()}`)
}

/** One purchase with its lines. */
export function getPurchase(id: number): Promise<PurchaseView> {
  return read<PurchaseView>(`/purchases/${id}`)
}

/**
 * Every purchase whose receipt still needs a person to check it, whenever it occurred, most recent
 * first. One page of the largest size the ledger serves: a queue longer than that is a backlog no
 * one is working through on a phone.
 */
export function listPurchasesNeedingReview(): Promise<PurchaseView[]> {
  const query = new URLSearchParams({ state: 'NeedsReview', take: '200' })

  return read<PurchaseView[]>(`/purchases?${query.toString()}`)
}

/** The merchant dictionary. Active entries only, which is what a display name is resolved from. */
export function listMerchants(): Promise<MerchantView[]> {
  return read<MerchantView[]>('/merchants')
}

/** The category dictionary. */
export function listCategories(): Promise<CategoryView[]> {
  return read<CategoryView[]>('/categories')
}

/** The unit dictionary, addressed by code the way categories are (D8 in the API). */
export function listUnits(): Promise<UnitView[]> {
  return read<UnitView[]>('/units')
}

/** How many purchases the ledger holds, across every date, not only the month Home shows. */
export async function countPurchases(): Promise<number> {
  const { count } = await read<{ count: number }>('/purchases/count')

  return count
}

/**
 * The ledger as a CSV file, for every purchase or an inclusive range: the bytes the ledger wrote,
 * untouched, for the caller to save (ledger-export).
 */
export function exportPurchases(range?: DateRange): Promise<Blob> {
  const query = range
    ? `?${new URLSearchParams({ from: range.from, to: range.to }).toString()}`
    : ''

  return readBlob(`/purchases/export${query}`, 'text/csv')
}

/**
 * A purchase's receipt image, as the bytes the ledger stored. Read as a file rather than pointed at
 * from an `<img>`, because an image element cannot carry the sign-in token (add-google-sign-in D8).
 */
export function getReceiptImage(id: number): Promise<Blob> {
  return readBlob(`/purchases/${id}/receipt/content`, 'image/*')
}
