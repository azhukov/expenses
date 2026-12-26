import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router'

import { LedgerError } from '../api/client'
import {
  queryKeys,
  refreshAfterPurchaseChange,
  useCategories,
  useMerchants,
  usePurchase,
  useUnits,
} from '../api/queries'
import { getReceiptImage } from '../api/reads'
import type { CategoryView, PurchaseView, UnitView } from '../api/types'
import { markPurchaseReviewed } from '../api/writes'
import { DeletePurchaseDialog } from '../components/DeletePurchaseDialog'
import { describeMoment, formatAmount } from '../format/format'
import { accountName, categoryName, merchantLabel } from '../labels/labels'

import styles from './PurchaseScreen.module.css'

const NOT_FOUND = 'purchase.not_found'

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

function quantityOf(quantity: number, unitId: number | null, units: UnitView[]): string {
  const unit = units.find(each => each.id === unitId)

  return unit === undefined ? String(quantity) : `${quantity} ${unit.symbol}`
}

/**
 * One purchase, opened from a list: the receipt beside the lines it was read into, so the two can be
 * checked against each other, and the three things to do about it — edit, accept as it stands, or
 * delete (add-purchase-review-and-edit, D9). A family member's purchase is only shown: the ledger lets
 * nobody but them change it (add-families).
 *
 * Back is history, not a fixed link: the purchase was opened from the recent list or from the review
 * queue, and back must return to whichever it was. Arriving with no history of the app's own, it
 * goes home.
 */
export function PurchaseScreen() {
  const id = Number(useParams().id)
  const purchase = usePurchase(id)
  const navigate = useNavigate()
  const location = useLocation()

  function back() {
    if (location.key === 'default') {
      void navigate('/')
    } else {
      void navigate(-1)
    }
  }

  return (
    <main className={styles.page}>
      <header className={styles.header}>
        <button type="button" className={styles.back} onClick={back}>
          ← Back
        </button>
      </header>

      {purchase.data !== undefined ? (
        <Loaded purchase={purchase.data} onLeave={back} />
      ) : purchase.isError ? (
        <Unreadable error={purchase.error} onRetry={() => void purchase.refetch()} />
      ) : (
        <p className={styles.note} role="status">
          Loading the purchase…
        </p>
      )}
    </main>
  )
}

function Unreadable({ error, onRetry }: { error: unknown; onRetry: () => void }) {
  if (error instanceof LedgerError && error.code === NOT_FOUND) {
    return (
      <div className={styles.note}>
        <p>This purchase no longer exists.</p>
        <Link to="/" className={styles.quiet}>
          Back to home
        </Link>
      </div>
    )
  }

  return (
    <div className={styles.note}>
      <p role="alert">{messageOf(error)}</p>
      <button type="button" className={styles.quiet} onClick={onRetry}>
        Try again
      </button>
    </div>
  )
}

function Loaded({ purchase, onLeave }: { purchase: PurchaseView; onLeave: () => void }) {
  const client = useQueryClient()
  const merchants = useMerchants()
  const categories = useCategories()
  const units = useUnits()
  const [isDeleting, setIsDeleting] = useState(false)
  const [isAccepting, setIsAccepting] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  const merchant = merchantLabel(purchase, merchants.data ?? [])
  const when = describeMoment(purchase.occurredAt)
  const amount = formatAmount(purchase.amount)
  const needsReview = purchase.isMine && purchase.extractionState === 'NeedsReview'

  async function accept() {
    setFailure(null)
    setIsAccepting(true)

    try {
      const reviewed = await markPurchaseReviewed(purchase.id)
      client.setQueryData(queryKeys.purchase(purchase.id), reviewed)
      await refreshAfterPurchaseChange(client, purchase.id)
    } catch (error) {
      setFailure(messageOf(error))
    } finally {
      setIsAccepting(false)
    }
  }

  return (
    <>
      <section className={styles.summary}>
        <h1 className={styles.merchant}>{merchant}</h1>
        <p className={styles.when}>{when}</p>
        <p className={styles.amount} data-testid="purchase-amount">
          {amount}
        </p>
        {purchase.isMine ? null : (
          <p className={styles.when}>Recorded by {accountName(purchase.recordedBy)}</p>
        )}
      </section>

      {purchase.alsoRecordedBy === null ? null : (
        <p className={styles.review} data-testid="recorded-twice">
          {accountName(purchase.alsoRecordedBy)} recorded this receipt too, so the family’s total
          counts it twice. One of the two can be deleted by whoever recorded it.
        </p>
      )}

      {needsReview ? (
        <div className={styles.review} data-testid="needs-review">
          <p>
            Extraction was unsure of this receipt when it was recorded. Check the lines against the
            receipt, then accept them or edit them.
          </p>
        </div>
      ) : null}

      {purchase.extractionState === 'Reviewed' ? (
        <p className={styles.reviewed} data-testid="reviewed">
          <span aria-hidden="true">✓ </span>Checked against the receipt
        </p>
      ) : null}

      {failure === null ? null : (
        <p className={styles.failure} role="alert">
          {failure}
        </p>
      )}

      {purchase.isMine ? (
        <div className={styles.actions}>
          {needsReview ? (
            <button
              type="button"
              className={styles.primary}
              disabled={isAccepting}
              onClick={() => void accept()}
            >
              Looks right
            </button>
          ) : null}
          <Link to={`/purchases/${purchase.id}/edit`} className={styles.quiet}>
            Edit
          </Link>
          <button type="button" className={styles.danger} onClick={() => setIsDeleting(true)}>
            Delete
          </button>
        </div>
      ) : null}

      <Lines purchase={purchase} categories={categories.data ?? []} units={units.data ?? []} />

      {purchase.hasReceiptImage ? (
        <figure className={styles.receipt} data-testid="receipt-frame">
          <ReceiptImage purchaseId={purchase.id} />
        </figure>
      ) : null}

      {isDeleting ? (
        <DeletePurchaseDialog
          purchaseId={purchase.id}
          when={when}
          merchant={merchant}
          amount={amount}
          onClose={() => setIsDeleting(false)}
          onDeleted={() => {
            // Away first, so the screen does not read the purchase again and report it missing.
            onLeave()
            client.removeQueries({ queryKey: queryKeys.purchase(purchase.id) })
            void refreshAfterPurchaseChange(client, purchase.id)
          }}
        />
      ) : null}
    </>
  )
}

function Lines({
  purchase,
  categories,
  units,
}: {
  purchase: PurchaseView
  categories: CategoryView[]
  units: UnitView[]
}) {
  return (
    <ul className={styles.lines}>
      {purchase.expenses.map(expense => (
        <li key={expense.id} className={styles.line} data-testid="purchase-line">
          <div className={styles.what}>
            <span className={styles.description}>{expense.description}</span>
            <span className={styles.detail}>
              <span>{quantityOf(expense.quantity, expense.unitId, units)}</span>
              <span>{categoryName(expense.categoryId, categories, expense.categoryRaw)}</span>
            </span>
          </div>
          <span className={styles.lineAmount}>{formatAmount(expense.amount)}</span>
        </li>
      ))}
    </ul>
  )
}

/**
 * The receipt image, fetched with the sign-in token and shown from its bytes (add-google-sign-in
 * D8). A failure is said where the image would be, and the rest of the purchase stays as it is.
 */
function ReceiptImage({ purchaseId }: { purchaseId: number }) {
  const [url, setUrl] = useState<string | null>(null)
  const [failed, setFailed] = useState(false)

  useEffect(() => {
    let cancelled = false
    let created: string | null = null

    getReceiptImage(purchaseId).then(
      image => {
        if (!cancelled) {
          created = URL.createObjectURL(image)
          setUrl(created)
        }
      },
      () => {
        if (!cancelled) {
          setFailed(true)
        }
      },
    )

    return () => {
      cancelled = true

      if (created) {
        URL.revokeObjectURL(created)
      }
    }
  }, [purchaseId])

  if (failed) {
    return <p className={styles.imageFailure}>The receipt image could not be loaded.</p>
  }

  return url ? <img className={styles.image} src={url} alt="Receipt" /> : null
}
