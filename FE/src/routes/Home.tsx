import { useMemo, useState } from 'react'
import { Link } from 'react-router'

import { LedgerError } from '../api/client'
import { useMerchants, useMyAccount, usePurchases, useReviewQueue } from '../api/queries'
import { useSignIn } from '../auth/useSignIn'
import { CaptureControl } from '../capture/CaptureControl'
import { ExportDialog } from '../components/ExportDialog'
import { MonthHeader } from '../components/MonthHeader'
import { RecentList } from '../components/RecentList'
import { ReviewBanner } from '../components/ReviewBanner'
import { accountName } from '../labels/labels'
import { currentMonthRange, monthTotal, recentPurchases } from '../month/month'

import styles from './Home.module.css'

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

/**
 * A launcher, not a dashboard. Capture is the point of the screen; the month's figures and the
 * recent few are what make it possible to tell whether a purchase was already logged (D1).
 *
 * One request answers two of its questions: the total and the recent slice are derived from the same
 * month response (D5). The review count is the review queue's own length, across every month, so
 * the banner and the queue it opens can never disagree (add-purchase-review-and-edit). The merchant
 * dictionary is a separate query on purpose — its failure degrades a row to what the receipt
 * printed, and must not fail the page (D6).
 *
 * The month is the family's, read whole whether or not there is one: each purchase says whose it is,
 * so the reader's own share needs no second request. The family itself is on the account; while that
 * is unread, only the reader's own total is shown, as theirs, since a shared figure without its label
 * would pass for it (add-families, D11).
 */
export function Home() {
  const range = useMemo(() => currentMonthRange(), [])
  const purchases = usePurchases(range, 'family')
  const merchants = useMerchants()
  const reviewQueue = useReviewQueue()
  const [isExporting, setIsExporting] = useState(false)
  const { state: signInState } = useSignIn()
  const account = signInState?.status === 'signed-in' ? signInState.email : null
  const family = useMyAccount().data?.family?.name ?? null

  const month = purchases.data ?? []
  const own = monthTotal(month.filter(purchase => purchase.isMine))

  return (
    <div className={styles.page} data-testid="page">
      <MonthHeader
        own={own}
        family={family === null ? null : { name: family, total: monthTotal(month) }}
      />

      {/* Deliberately quiet: capture stays the one prominent control on this screen. */}
      <nav className={styles.tools}>
        {/* Who is signed in, as text: signing out stays in Settings (polish-sign-out). */}
        {account ? (
          <span className={styles.account} data-testid="account">
            {accountName(account)}
          </span>
        ) : null}
        <div className={styles.toolLinks}>
          {/* Clearing the ledger lives in Settings, a screen away from capture (D7). */}
          <Link to="/settings" className={styles.tool}>
            Settings
          </Link>
          {/* Offered even when this month is empty: Home cannot see the months before it. */}
          <button type="button" className={styles.tool} onClick={() => setIsExporting(true)}>
            Export
          </button>
        </div>
      </nav>

      {/* A queue that cannot be read reports nothing here: the banner is a reminder, not a page. */}
      <ReviewBanner count={reviewQueue.data?.length ?? 0} />

      <main className={styles.recent} data-testid="recent">
        <RecentList
          purchases={recentPurchases(month)}
          merchants={merchants.data ?? []}
          isPending={purchases.isPending}
          failure={purchases.isError ? messageOf(purchases.error) : null}
          onRetry={() => void purchases.refetch()}
        />
      </main>

      <div className={styles.capture} data-testid="capture-dock">
        <CaptureControl />
      </div>

      {isExporting ? <ExportDialog family={family} onClose={() => setIsExporting(false)} /> : null}
    </div>
  )
}
