import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react'

import { LedgerError } from '../api/client'
import { deletePurchase } from '../api/writes'

import styles from './DeletePurchaseDialog.module.css'

interface Props {
  purchaseId: number
  /** How the purchase is named on its screen: when, where and how much, already written out. */
  when: string
  merchant: string
  amount: string
  onDeleted: () => void
  onClose: () => void
}

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

/**
 * The one step between Delete and a purchase gone for good. It names the purchase the way its screen
 * does, so the user confirms the one they are looking at, and says that nothing brings it back.
 * Focus starts on Cancel, the choice that loses nothing (add-purchase-review-and-edit, D9).
 */
export function DeletePurchaseDialog({
  purchaseId,
  when,
  merchant,
  amount,
  onDeleted,
  onClose,
}: Props) {
  const [failure, setFailure] = useState<string | null>(null)
  const [isDeleting, setIsDeleting] = useState(false)
  const cancel = useRef<HTMLButtonElement>(null)
  const headingId = useId()
  const bodyId = useId()

  useEffect(() => {
    cancel.current?.focus()
  }, [])

  async function confirm() {
    setFailure(null)
    setIsDeleting(true)

    try {
      await deletePurchase(purchaseId)
    } catch (error) {
      setFailure(messageOf(error))
      setIsDeleting(false)

      return
    }

    onDeleted()
  }

  function closeOnEscape(event: KeyboardEvent<HTMLDivElement>) {
    if (event.key === 'Escape' && !isDeleting) {
      onClose()
    }
  }

  return (
    <div className={styles.backdrop}>
      <div
        role="alertdialog"
        aria-modal="true"
        aria-labelledby={headingId}
        aria-describedby={bodyId}
        className={styles.dialog}
        onKeyDown={closeOnEscape}
      >
        <h2 id={headingId} className={styles.title}>
          Delete this purchase?
        </h2>

        <div id={bodyId} className={styles.body}>
          <p>
            {merchant}, {when}, {amount}, with all of its lines.
          </p>
          <p className={styles.warning}>This cannot be undone.</p>

          {failure === null ? null : (
            <p role="alert" className={styles.failure}>
              {failure}
            </p>
          )}
        </div>

        <div className={styles.actions}>
          <button
            ref={cancel}
            type="button"
            className={styles.cancel}
            disabled={isDeleting}
            onClick={onClose}
          >
            Cancel
          </button>
          <button
            type="button"
            className={styles.confirm}
            disabled={isDeleting}
            onClick={() => void confirm()}
          >
            Delete purchase
          </button>
        </div>
      </div>
    </div>
  )
}
