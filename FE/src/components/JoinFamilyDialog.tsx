import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react'

import { LedgerError } from '../api/client'
import { useLostAdministrator } from '../api/queries'
import type { FamilyReference, UserView } from '../api/types'
import { setFamily } from '../api/writes'

import styles from './JoinFamilyDialog.module.css'

interface Props {
  user: UserView
  family: FamilyReference
  onJoined: () => void
  onClose: () => void
}

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

/**
 * Asked before someone joins a family, because it opens everything they and its members have ever
 * recorded to one another, which leaving again does not take back once it was read (add-families).
 * Focus starts on Cancel, the choice that changes nothing.
 */
export function JoinFamilyDialog({ user, family, onJoined, onClose }: Props) {
  const [failure, setFailure] = useState<string | null>(null)
  const [isSaving, setIsSaving] = useState(false)
  const lostAdministrator = useLostAdministrator()
  const cancel = useRef<HTMLButtonElement>(null)
  const headingId = useId()
  const bodyId = useId()

  useEffect(() => {
    cancel.current?.focus()
  }, [])

  async function confirm() {
    setFailure(null)
    setIsSaving(true)

    try {
      await setFamily(user.id, family.id)
    } catch (error) {
      if (!lostAdministrator(error)) {
        setFailure(messageOf(error))
        setIsSaving(false)
      }

      return
    }

    onJoined()
  }

  function closeOnEscape(event: KeyboardEvent<HTMLDivElement>) {
    if (event.key === 'Escape' && !isSaving) {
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
          Put them in {family.name}?
        </h2>

        <div id={bodyId} className={styles.body}>
          <p className={styles.email}>{user.email}</p>
          <p>
            They and the members of {family.name} will see all of each other’s purchases, past ones
            included.
          </p>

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
            disabled={isSaving}
            onClick={onClose}
          >
            Cancel
          </button>
          <button
            type="button"
            className={styles.confirm}
            disabled={isSaving}
            onClick={() => void confirm()}
          >
            Put in family
          </button>
        </div>
      </div>
    </div>
  )
}
