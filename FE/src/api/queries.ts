import { type QueryClient, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback } from 'react'

import { LedgerError, NOT_ADMINISTRATOR } from './client'
import {
  countPurchases,
  readMyAccount,
  getPurchase,
  listCategories,
  listMerchants,
  listPurchases,
  listPurchasesNeedingReview,
  listUnits,
  listUsers,
  listFamilies,
  type DateRange,
  type Scope,
} from './reads'
import type { AccountView } from './types'

const HOUR = 60 * 60 * 1000

export const queryKeys = {
  /** Every month's purchases share this prefix, so one invalidation refreshes them all. */
  allPurchases: ['purchases'] as const,
  purchases: (range: DateRange, scope: Scope = 'mine') =>
    ['purchases', range.from, range.to, scope] as const,
  purchaseCount: ['purchase-count'] as const,
  /** Singular, so that invalidating every month's list by its prefix never reaches one purchase. */
  purchase: (id: number) => ['purchase', id] as const,
  reviewQueue: ['review-queue'] as const,
  merchants: ['merchants'] as const,
  categories: ['categories'] as const,
  units: ['units'] as const,
  /** The signed-in user's own account: whether they hold an MCP key, never the key (add-users). */
  account: ['account'] as const,
  /** Every user of the ledger, which only an administrator may read (add-users-screen). */
  users: ['users'] as const,
  /** Every family and its size, for administrators as well (add-families). */
  families: ['families'] as const,
}

/**
 * The month as one list, however many pages it takes. Home's three questions — the total, the review count and the recent
 * few — are all derived from this one response rather than from an aggregation endpoint that does
 * not exist (D5).
 */
export function usePurchases(range: DateRange, scope: Scope = 'mine') {
  return useQuery({
    queryKey: queryKeys.purchases(range, scope),
    queryFn: () => listPurchases(range, scope),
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

/**
 * Every user, asked for only once the reader is known to be an administrator, so that nobody else's
 * screen sends a request the ledger would refuse (add-users-screen D2).
 */
export function useUsers(enabled: boolean) {
  return useQuery({
    queryKey: queryKeys.users,
    queryFn: listUsers,
    staleTime: 0,
    enabled,
  })
}

/** Every family, asked for only once the reader is known to be an administrator, as the users are. */
export function useFamilies(enabled: boolean) {
  return useQuery({
    queryKey: queryKeys.families,
    queryFn: listFamilies,
    staleTime: 0,
    enabled,
  })
}

/**
 * After a family is created, renamed or deleted, or someone joins or leaves one: the families and
 * the users that show them, and what the reader sees through their own, which is the family on their
 * account and the purchases it shares with them.
 */
export async function refreshAfterFamilyChange(client: QueryClient): Promise<void> {
  await Promise.all([
    client.invalidateQueries({ queryKey: queryKeys.families }),
    client.invalidateQueries({ queryKey: queryKeys.users }),
    client.invalidateQueries({ queryKey: queryKeys.account }),
    client.invalidateQueries({ queryKey: queryKeys.allPurchases }),
  ])
}

/**
 * What to do with a failure to read or manage users: answers whether it means the reader is no longer
 * an administrator, and if so corrects the held account and drops the users (add-users-screen D3).
 * The account is corrected at once, on the ledger's word, and then read again, so that the users
 * are gone from the screen even where that reading fails.
 */
export function useLostAdministrator() {
  const client = useQueryClient()

  return useCallback(
    (error: unknown): boolean => {
      if (!(error instanceof LedgerError) || error.code !== NOT_ADMINISTRATOR) {
        return false
      }

      client.setQueryData<AccountView>(
        queryKeys.account,
        account => account && { ...account, isAdmin: false },
      )
      client.removeQueries({ queryKey: queryKeys.users })
      client.removeQueries({ queryKey: queryKeys.families })
      void client.invalidateQueries({ queryKey: queryKeys.account })

      return true
    },
    [client],
  )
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
