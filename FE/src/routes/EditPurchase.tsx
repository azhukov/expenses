import { useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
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
import type { CategoryView, MerchantView, PurchaseView, UnitView } from '../api/types'
import { updatePurchase } from '../api/writes'
import { type Edits, editsFromPurchase, revisionOf } from '../capture/review'

import styles from './EditPurchase.module.css'
import { CaptureReviewForm } from './CaptureReviewForm'

const OCCURRENCE_CONFLICT = 'purchase.occurrence_conflict'

/**
 * A recorded purchase in the form a capture is reviewed in, so that the two cannot drift apart
 * (add-purchase-review-and-edit, D9). It waits for the purchase and the dictionaries, as the capture
 * review does, because the lines are seeded once and address units and categories by code.
 *
 * Saving or cancelling returns to the purchase screen it was opened from. Arriving with no history
 * of the app's own, it goes to that purchase's screen instead.
 */
export function EditPurchase() {
  const id = Number(useParams().id)
  const purchase = usePurchase(id)
  const categories = useCategories()
  const units = useUnits()
  const merchants = useMerchants()
  const navigate = useNavigate()
  const location = useLocation()

  function leave() {
    if (location.key === 'default') {
      void navigate(`/purchases/${id}`, { replace: true })
    } else {
      void navigate(-1)
    }
  }

  // The merchants are not waited for on failure: without them the printed text still starts the
  // merchant field, and only the tax number that keeps the same merchant is lost.
  const merchantsSettled = merchants.data !== undefined || merchants.isError

  if (
    purchase.data !== undefined &&
    categories.data !== undefined &&
    units.data !== undefined &&
    merchantsSettled
  ) {
    return (
      <Editing
        purchase={purchase.data}
        categories={categories.data}
        units={units.data}
        merchants={merchants.data ?? []}
        onLeave={leave}
      />
    )
  }

  const missing = [purchase, categories, units].filter(query => query.data === undefined)

  if (missing.some(query => query.isError)) {
    return (
      <div className={styles.stuck}>
        <p role="alert" className={styles.failure}>
          {purchase.error instanceof LedgerError
            ? purchase.error.message
            : 'The purchase, units and categories could not be loaded.'}
        </p>
        <button
          type="button"
          className={styles.retry}
          onClick={() => {
            for (const query of missing) {
              void query.refetch()
            }
          }}
        >
          Try again
        </button>
      </div>
    )
  }

  return (
    <div className={styles.waiting}>
      <p role="status">Preparing the purchase…</p>
    </div>
  )
}

interface EditingProps {
  purchase: PurchaseView
  categories: CategoryView[]
  units: UnitView[]
  merchants: MerchantView[]
  onLeave: () => void
}

function Editing({ purchase, categories, units, merchants, onLeave }: EditingProps) {
  const client = useQueryClient()
  const [failure, setFailure] = useState<string | null>(null)
  const [conflictingId, setConflictingId] = useState<number | null>(null)
  const [isSaving, setIsSaving] = useState(false)

  const [initial] = useState(() =>
    editsFromPurchase(
      purchase,
      id => categories.find(category => category.id === id)?.code ?? '',
      id => units.find(unit => unit.id === id)?.code ?? '',
      merchants,
    ),
  )

  async function save(edits: Edits) {
    setFailure(null)
    setConflictingId(null)
    setIsSaving(true)

    try {
      const revised = await updatePurchase(purchase.id, revisionOf(edits, purchase, merchants))
      client.setQueryData(queryKeys.purchase(purchase.id), revised)
    } catch (error) {
      if (error instanceof LedgerError && error.code === OCCURRENCE_CONFLICT) {
        setFailure('A purchase with this date, time and amount already exists.')
        const other = error.fields.conflictingPurchaseId
        setConflictingId(typeof other === 'number' ? other : null)
      } else {
        setFailure(
          error instanceof LedgerError ? error.message : 'The ledger could not be reached.',
        )
      }

      setIsSaving(false)

      return
    }

    onLeave()
    await Promise.all([
      refreshAfterPurchaseChange(client, purchase.id),
      // A saved line may have taught a unit a new spelling.
      client.invalidateQueries({ queryKey: queryKeys.units }),
    ])
  }

  return (
    <CaptureReviewForm
      initial={initial}
      categories={categories}
      units={units}
      onConfirm={edits => void save(edits)}
      failure={failure}
      failureAction={
        conflictingId === null ? null : (
          <Link to={`/purchases/${conflictingId}`}>Open that purchase</Link>
        )
      }
      isConfirming={isSaving}
      submitLabel="Save"
      onCancel={onLeave}
    />
  )
}
