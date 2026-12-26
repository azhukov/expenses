import { useQueryClient } from '@tanstack/react-query'
import { useId, useState } from 'react'

import { LedgerError } from '../api/client'
import { refreshAfterFamilyChange, useLostAdministrator } from '../api/queries'
import type { FamilyReference, UserView } from '../api/types'
import { setFamily } from '../api/writes'
import { JoinFamilyDialog } from './JoinFamilyDialog'

import styles from './FamilyChoice.module.css'

interface Props {
  user: UserView
  families: FamilyReference[]
}

function messageOf(error: unknown): string {
  return error instanceof LedgerError ? error.message : 'The ledger could not be reached.'
}

/**
 * Which family a user is in. The control always shows the family the ledger holds, never a choice
 * still to be confirmed or one it refused. Leaving a family is not confirmed: it reveals nothing.
 */
export function FamilyChoice({ user, families }: Props) {
  const client = useQueryClient()
  const fieldId = useId()
  const failureId = useId()
  const [joining, setJoining] = useState<FamilyReference | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const [isSaving, setIsSaving] = useState(false)
  const lostAdministrator = useLostAdministrator()

  // Their own family is a choice even while the list of families is unread.
  const { family } = user
  const choices =
    family === null || families.some(each => each.id === family.id)
      ? families
      : [family, ...families]

  async function leave() {
    setIsSaving(true)

    try {
      await setFamily(user.id, null)
      await refreshAfterFamilyChange(client)
    } catch (error) {
      if (!lostAdministrator(error)) {
        setFailure(messageOf(error))
      }
    } finally {
      setIsSaving(false)
    }
  }

  function choose(value: string) {
    setFailure(null)

    const chosen = choices.find(each => String(each.id) === value)

    if (chosen === undefined) {
      void leave()
    } else {
      setJoining(chosen)
    }
  }

  return (
    <div className={styles.choice}>
      <label htmlFor={fieldId}>Family</label>
      <select
        id={fieldId}
        className={styles.select}
        value={family === null ? '' : String(family.id)}
        disabled={isSaving}
        aria-describedby={failure === null ? undefined : failureId}
        onChange={event => choose(event.target.value)}
      >
        <option value="">No family</option>
        {choices.map(each => (
          <option key={each.id} value={String(each.id)}>
            {each.name}
          </option>
        ))}
      </select>

      {failure === null ? null : (
        <p id={failureId} role="alert" className={styles.failure}>
          {failure}
        </p>
      )}

      {joining === null ? null : (
        <JoinFamilyDialog
          user={user}
          family={joining}
          onClose={() => setJoining(null)}
          onJoined={() => {
            setJoining(null)
            void refreshAfterFamilyChange(client)
          }}
        />
      )}
    </div>
  )
}
