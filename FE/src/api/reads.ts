import { read, readBlob } from './client'
import type {
  AccountView,
  CategoryView,
  FamilyView,
  MerchantView,
  PurchaseView,
  UnitView,
  UserView,
} from './types'

/** A range of occurrence dates, as the API's `DateOnly` query parameters: `yyyy-MM-dd`. */
export interface DateRange {
  from: string
  to: string
}

/**
 * Whose purchases a read covers: the user's own, which is the ledger's default, or their whole
 * family's. For a user in no family the two are the same (add-families).
 */
export type Scope = 'mine' | 'family'

/** The largest page the ledger serves; asking for less only means more round trips. */
const PAGE_SIZE = 200

/**
 * Every purchase occurring in a date range, most recent first — the order the API already returns.
 * The API pages its listing (50 by default), so this reads page after page until a short one: a
 * month total summed from the first page alone silently drops the oldest purchases. A purchase
 * recorded between two reads shifts the pages and would repeat one, so repeats are dropped by id.
 */
export async function listPurchases(
  range: DateRange,
  scope: Scope = 'mine',
): Promise<PurchaseView[]> {
  const purchases: PurchaseView[] = []
  const seen = new Set<number>()

  for (let skip = 0; ; skip += PAGE_SIZE) {
    const query = new URLSearchParams({
      from: range.from,
      to: range.to,
      skip: String(skip),
      take: String(PAGE_SIZE),
    })

    if (scope === 'family') {
      query.set('scope', scope)
    }

    const page = await read<PurchaseView[]>(`/purchases?${query.toString()}`)

    for (const purchase of page) {
      if (!seen.has(purchase.id)) {
        seen.add(purchase.id)
        purchases.push(purchase)
      }
    }

    if (page.length < PAGE_SIZE) {
      return purchases
    }
  }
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
export function exportPurchases(range?: DateRange, scope: Scope = 'mine'): Promise<Blob> {
  const query = new URLSearchParams(range ? { from: range.from, to: range.to } : {})

  if (scope === 'family') {
    query.set('scope', scope)
  }

  return readBlob(`/purchases/export${query.size > 0 ? `?${query.toString()}` : ''}`, 'text/csv')
}

/**
 * A purchase's receipt image, as the bytes the ledger stored. Read as a file rather than pointed at
 * from an `<img>`, because an image element cannot carry the sign-in token (add-google-sign-in D8).
 */
export function getReceiptImage(id: number): Promise<Blob> {
  return readBlob(`/purchases/${id}/receipt/content`, 'image/*')
}

/** The signed-in user's own account (add-users). */
export function readMyAccount(): Promise<AccountView> {
  return read<AccountView>('/me')
}

/** Every user of the ledger. Refused with `auth.not_administrator` for anyone else (add-users). */
export function listUsers(): Promise<UserView[]> {
  return read<UserView[]>('/users')
}

/** Every family, with how many members it has. Refused, as the users are, for anyone else. */
export function listFamilies(): Promise<FamilyView[]> {
  return read<FamilyView[]>('/families')
}
