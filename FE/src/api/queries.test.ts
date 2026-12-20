import { QueryClient } from '@tanstack/react-query'
import { describe, expect, it } from 'vitest'

import { queryKeys, refreshAfterPurchaseChange } from './queries'

/**
 * After a purchase is revised, accepted or deleted, every screen that shows it must read it again:
 * the month's list, the review queue, and the purchase itself (add-purchase-review-and-edit, D9).
 */
describe('Refreshing after a purchase changes', () => {
  function seeded() {
    const client = new QueryClient()
    client.setQueryData(queryKeys.purchases({ from: '2026-08-01', to: '2026-08-31' }), [])
    client.setQueryData(queryKeys.reviewQueue, [])
    client.setQueryData(queryKeys.purchase(42), { id: 42 })
    client.setQueryData(queryKeys.purchase(7), { id: 7 })
    client.setQueryData(queryKeys.units, [])

    return client
  }

  function invalidated(client: QueryClient, key: readonly unknown[]) {
    return client.getQueryState(key)?.isInvalidated
  }

  it('marks the lists, the review queue and that purchase as stale', async () => {
    const client = seeded()

    await refreshAfterPurchaseChange(client, 42)

    expect(invalidated(client, queryKeys.purchases({ from: '2026-08-01', to: '2026-08-31' }))).toBe(
      true,
    )
    expect(invalidated(client, queryKeys.reviewQueue)).toBe(true)
    expect(invalidated(client, queryKeys.purchase(42))).toBe(true)
  })

  it('leaves other purchases and the dictionaries alone', async () => {
    const client = seeded()

    await refreshAfterPurchaseChange(client, 42)

    expect(invalidated(client, queryKeys.purchase(7))).toBe(false)
    expect(invalidated(client, queryKeys.units)).toBe(false)
  })
})
