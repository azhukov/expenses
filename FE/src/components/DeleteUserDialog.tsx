import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react'

import { LedgerError } from '../api/client'
import { useLostAdministrator } from '../api/queries'
import type { UserView } from '../api/types'
import { deleteUser } from '../api/writes'

import styles from './DeleteUserDialog.module.css'

interface Props {
  user: UserView
  onDeleted: () => void
  onClose: () => void
}

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

/**
 * The one step between Delete and someone shut out of the ledger. The ledger refuses while they own
 * purchases, and says how many, so nothing here has to ask first. Focus starts on Cancel, the choice
 * that changes nothing (add-users-screen D7).
 */
export function DeleteUserDialog({ user, onDeleted, onClose }: Props) {
  const [failure, setFailure] = useState<string | null>(null)
  const [isDeleting, setIsDeleting] = useState(false)
  const lostAdministrator = useLostAdministrator()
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
      await deleteUser(user.id)
    } catch (error) {
      if (!lostAdministrator(error)) {
        setFailure(messageOf(error))
        setIsDeleting(false)
      }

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
          Delete this user?
        </h2>

        <div id={bodyId} className={styles.body}>
          <p className={styles.email}>{user.email}</p>
          <p>They will no longer be able to sign in, and their MCP key will stop working.</p>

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
            Delete user
          </button>
        </div>
      </div>
    </div>
  )
}
