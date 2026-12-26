import { useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, Navigate, useLocation, useNavigate, useParams } from 'react-router'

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
import { type Repeat, repeatOf } from '../capture/duplicates'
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

  // Reached by its address alone: nothing links here for a purchase the ledger would not let change.
  if (purchase.data?.isMine === false) {
    return <Navigate to={`/purchases/${id}`} replace />
  }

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
  const [repeat, setRepeat] = useState<Repeat | null>(null)

  /** The purchases the user has said this is not, kept so that no answer is asked for twice. */
  const [different, setDifferent] = useState<number[]>([])

  const [initial] = useState(() =>
    editsFromPurchase(
      purchase,
      id => categories.find(category => category.id === id)?.code ?? '',
      id => units.find(unit => unit.id === id)?.code ?? '',
      merchants,
    ),
  )

  async function save(edits: Edits, notDuplicateOf: number[]) {
    setFailure(null)
    setRepeat(null)
    setConflictingId(null)
    setIsSaving(true)

    try {
      const revised = await updatePurchase(purchase.id, {
        ...revisionOf(edits, purchase, merchants),
        ...(notDuplicateOf.length > 0 ? { notDuplicateOf } : {}),
      })
      client.setQueryData(queryKeys.purchase(purchase.id), revised)
    } catch (error) {
      const repeated = repeatOf(error)

      if (repeated?.kind === 'possible') {
        setRepeat(repeated)
      } else if (error instanceof LedgerError && error.code === OCCURRENCE_CONFLICT) {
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

  /** Nothing is saved, and what was entered stays, so the user can correct it or leave. */
  function leaveUnsaved(other: number) {
    setRepeat(null)
    setFailure('The edit was not saved.')
    setConflictingId(other)
  }

  return (
    <CaptureReviewForm
      initial={initial}
      categories={categories}
      units={units}
      onConfirm={edits => void save(edits, different)}
      failure={failure}
      failureAction={
        conflictingId === null ? null : (
          <Link to={`/purchases/${conflictingId}`}>Open that purchase</Link>
        )
      }
      question={
        repeat === null
          ? null
          : {
              match: repeat.purchase,
              onSame: () => leaveUnsaved(repeat.purchase.purchaseId),
              onDifferent: edits => {
                const answered = [...different, repeat.purchase.purchaseId]
                setDifferent(answered)
                void save(edits, answered)
              },
            }
      }
      isConfirming={isSaving}
      submitLabel="Save"
      onCancel={onLeave}
    />
  )
}
