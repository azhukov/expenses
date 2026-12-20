import { useId } from 'react'

import type { MerchantView, PurchaseView } from '../api/types'
import { groupByDay } from '../format/format'
import { PurchaseRow } from './PurchaseRow'

import styles from './RecentList.module.css'

interface Props {
  purchases: PurchaseView[]
  merchants: MerchantView[]
  isPending: boolean
  failure: string | null
  onRetry: () => void
  /** What is said while the list is read. The review queue reads a different list. */
  loadingMessage?: string
}

/**
 * The supporting half of the launcher. Every state it can be in — loading, empty, failed — leaves
 * the capture control above it untouched, because capturing does not depend on any of this (D1).
 */
export function RecentList({
  purchases,
  merchants,
  isPending,
  failure,
  onRetry,
  loadingMessage = 'Loading recent purchases…',
}: Props) {
  if (isPending) {
    return (
      <p className={styles.note} role="status">
        {loadingMessage}
      </p>
    )
  }

  if (failure !== null) {
    return (
      <div className={styles.note} role="alert">
        {/* The ledger's own words, not a second vocabulary invented here. */}
        <p>Purchases could not be loaded. {failure}</p>
        <button className={styles.retry} type="button" onClick={onRetry}>
          Try again
        </button>
      </div>
    )
  }

  if (purchases.length === 0) {
    return <p className={styles.note}>Nothing recorded yet.</p>
  }

  return <DayGroups purchases={purchases} merchants={merchants} />
}

/**
 * One section per day, under a heading that says which day, so that when a purchase happened is
 * read once per day rather than repeated on every row (receipt-design-identity, D4). Each section
 * is a labelled region, so a screen reader can move from day to day.
 */
function DayGroups({ purchases, merchants }: Pick<Props, 'purchases' | 'merchants'>) {
  const id = useId()

  return (
    <div className={styles.list}>
      {groupByDay(purchases).map((group, index) => (
        <section key={group.day} className={styles.day} aria-labelledby={`${id}-${index}`}>
          <h2 id={`${id}-${index}`} className={styles.heading}>
            {group.day}
          </h2>
          <ul>
            {group.items.map(purchase => (
              <PurchaseRow key={purchase.id} purchase={purchase} merchants={merchants} />
            ))}
          </ul>
        </section>
      ))}
    </div>
  )
}
