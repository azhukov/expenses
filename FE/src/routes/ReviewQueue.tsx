import { Link } from 'react-router'

import { LedgerError } from '../api/client'
import { useMerchants, useReviewQueue } from '../api/queries'
import { RecentList } from '../components/RecentList'

import styles from './ReviewQueue.module.css'

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

/**
 * Every purchase whose receipt still needs a person to check it, whenever it occurred, most recent
 * first and grouped by day as the home screen's list is. Opening one leads to its screen; once it is
 * accepted or edited it is no longer listed here (add-purchase-review-and-edit).
 */
export function ReviewQueue() {
  const queue = useReviewQueue()
  const merchants = useMerchants()

  return (
    <main className={styles.page}>
      <header className={styles.header}>
        <Link to="/" className={styles.back}>
          ← Back
        </Link>
        <h1 className={styles.title}>Needs review</h1>
      </header>

      {queue.data?.length === 0 ? (
        <div className={styles.empty}>
          <p>Nothing needs review.</p>
          <Link to="/" className={styles.home}>
            Back to home
          </Link>
        </div>
      ) : (
        <RecentList
          purchases={queue.data ?? []}
          merchants={merchants.data ?? []}
          isPending={queue.isPending}
          failure={queue.isError ? messageOf(queue.error) : null}
          onRetry={() => void queue.refetch()}
          loadingMessage="Loading purchases that need review…"
        />
      )}
    </main>
  )
}
