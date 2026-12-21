import { type QueryClient, useQuery } from '@tanstack/react-query'

import {
  countPurchases,
  readMyAccount,
  getPurchase,
  listCategories,
  listMerchants,
  listPurchases,
  listPurchasesNeedingReview,
  listUnits,
  type DateRange,
} from './reads'

const HOUR = 60 * 60 * 1000

export const queryKeys = {
  /** Every month's purchases share this prefix, so one invalidation refreshes them all. */
  allPurchases: ['purchases'] as const,
  purchases: (range: DateRange) => ['purchases', range.from, range.to] as const,
  purchaseCount: ['purchase-count'] as const,
  /** Singular, so that invalidating every month's list by its prefix never reaches one purchase. */
  purchase: (id: number) => ['purchase', id] as const,
  reviewQueue: ['review-queue'] as const,
  merchants: ['merchants'] as const,
  categories: ['categories'] as const,
  units: ['units'] as const,
  /** The signed-in user's own account: whether they hold an MCP key, never the key (add-users). */
  account: ['account'] as const,
}

/**
 * The month as one list, however many pages it takes. Home's three questions — the total, the review count and the recent
 * few — are all derived from this one response rather than from an aggregation endpoint that does
 * not exist (D5).
 */
export function usePurchases(range: DateRange) {
  return useQuery({
    queryKey: queryKeys.purchases(range),
    queryFn: () => listPurchases(range),
  })
}

/**
 * The dictionaries, each its own query with a long stale time. Separate on purpose: reference data
 * failing must degrade a row to its verbatim receipt text, never fail the page (D6).
 */
export function useMerchants() {
  return useQuery({
    queryKey: queryKeys.merchants,
    queryFn: listMerchants,
    staleTime: HOUR,
  })
}

export function useCategories() {
  return useQuery({
    queryKey: queryKeys.categories,
    queryFn: listCategories,
    staleTime: HOUR,
  })
}

export function useUnits() {
  return useQuery({
    queryKey: queryKeys.units,
    queryFn: listUnits,
    staleTime: HOUR,
  })
}

/**
 * The whole ledger's count, read only while a clear is being confirmed and never served stale: the
 * number shown is the number the clear will be told to expect.
 */
/** The signed-in user's account, read fresh whenever it is shown. */
export function useMyAccount() {
  return useQuery({
    queryKey: queryKeys.account,
    queryFn: readMyAccount,
    staleTime: 0,
  })
}

export function usePurchaseCount() {
  return useQuery({
    queryKey: queryKeys.purchaseCount,
    queryFn: countPurchases,
    staleTime: 0,
  })
}

/** One purchase with its lines, for the purchase screen and the form that edits it. */
export function usePurchase(id: number) {
  return useQuery({
    queryKey: queryKeys.purchase(id),
    queryFn: () => getPurchase(id),
  })
}

/**
 * Every purchase needing review, whenever it occurred. The home screen counts it and the review
 * queue lists it, from the one response, so the two can never disagree.
 */
export function useReviewQueue() {
  return useQuery({
    queryKey: queryKeys.reviewQueue,
    queryFn: listPurchasesNeedingReview,
  })
}

/**
 * After a purchase is revised, accepted or deleted: every list it may appear in, the review queue
 * and the purchase itself are read again when next shown, so returning to a screen shows the change
 * without a reload. The dictionaries are left alone; nothing here changes them except an alias, which
 * the form that teaches it refreshes itself.
 */
export async function refreshAfterPurchaseChange(client: QueryClient, id: number): Promise<void> {
  await Promise.all([
    client.invalidateQueries({ queryKey: queryKeys.allPurchases }),
    client.invalidateQueries({ queryKey: queryKeys.reviewQueue }),
    client.invalidateQueries({ queryKey: queryKeys.purchase(id) }),
  ])
}
